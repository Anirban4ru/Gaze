using System.Diagnostics;
using Gaze.Core.Config;
using Gaze.Core.Privacy;
using Gaze.Platform.Display;
using Microsoft.Extensions.Logging;
using Vortice.Direct3D11;

namespace Gaze.Overlay;

/// <summary>
/// Manages per-monitor Layer-0 Cover and Layer-1 Frost windows, capture tier ladder A→D,
/// display hot-plug/DPI changes, animations, and Z-order protection (§8).
/// All window manipulation methods MUST be invoked on the STA shell thread (or marshaled via postToShell).
/// </summary>
public sealed class OverlayManager : IDisposable
{
    private readonly IMonitorProvider _monitors;
    private readonly Action<Action> _postToShell;
    private readonly ILogger<OverlayManager> _logger;
    private readonly bool _excludeFromCapture;
    private readonly ZOrderGuard _zOrderGuard;

    private BlurPipeline? _pipeline;
    private readonly List<MonitorOverlayPair> _pairs = new();
    private GazeSettings _settings;
    private PrivacyReason _currentReason = PrivacyReason.None;
    private CaptureTier _activeTier = CaptureTier.Opaque;
    private CaptureTier? _forcedTier;
    private bool _isCovered;
    private bool _isRevealing;
    private bool _disposed;

    private CancellationTokenSource? _animCts;
    private System.Threading.Timer? _liveRefreshTimer;
    private Action? _onRevealCompleted;

    private sealed class MonitorOverlayPair : IDisposable
    {
        public MonitorDisplayInfo Info { get; set; }
        public CoverWindow Cover { get; }
        public FrostWindow? Frost { get; set; }
        public IMonitorCaptureSession? Capture { get; set; }

        public MonitorOverlayPair(MonitorDisplayInfo info, CoverWindow cover, FrostWindow? frost)
        {
            Info = info;
            Cover = cover;
            Frost = frost;
        }

        public void Dispose()
        {
            Capture?.Dispose();
            Frost?.Dispose();
            Cover.Dispose();
        }
    }

    private static readonly Action<ILogger, int, CaptureTier, Exception?> s_logInitialized =
        LoggerMessage.Define<int, CaptureTier>(LogLevel.Information, new EventId(4101, nameof(InitializeOnShellThread)),
            "Overlay initialized for {MonitorCount} monitor(s), active capture tier={Tier}");

    private static readonly Action<ILogger, double, Exception?> s_logCoverLatency =
        LoggerMessage.Define<double>(LogLevel.Debug, new EventId(4102, nameof(ShowCover)),
            "ShowCover completed in {LatencyMs:F2} ms");

    private static readonly Action<ILogger, string, Exception?> s_logFrostErr =
        LoggerMessage.Define<string>(LogLevel.Warning, new EventId(4103, nameof(ShowCover)),
            "Frost activation degraded cleanly to Cover layer: {Reason}");

    public OverlayManager(
        IMonitorProvider monitors,
        GazeSettings settings,
        Action<Action> postToShell,
        ILogger<OverlayManager> logger,
        bool excludeFromCapture = true)
    {
        _monitors = monitors;
        _settings = settings;
        _postToShell = postToShell;
        _logger = logger;
        _excludeFromCapture = excludeFromCapture;
        _zOrderGuard = new ZOrderGuard(() => _postToShell(AssertAllTopmost));
    }

    public CaptureTier ActiveTier => _activeTier;
    public bool IsCovered => _isCovered;
    public int MonitorWindowCount => _pairs.Count;
    public event Action<OverlayFaultKind>? OverlayFault;

    public IReadOnlyList<(nint CoverHandle, nint? FrostHandle, MonitorBounds Bounds)> GetOverlayWindowsSnapshot() =>
        _pairs.Select(p => (p.Cover.Handle, p.Frost?.Handle, p.Cover.Bounds)).ToArray();

    /// <summary>Test hook to force capture tier fallback (§16.4).</summary>
    public void SetForcedTierForTesting(CaptureTier? tier) => _forcedTier = tier;

    public void InitializeOnShellThread(Action? onRevealCompleted = null)
    {
        _onRevealCompleted = onRevealCompleted;
        _ = CaptureLadder.EnsureBorderlessAccessAsync();

        try
        {
            _pipeline ??= new BlurPipeline();
        }
        catch (Exception ex)
        {
            _pipeline = null;
            _activeTier = CaptureTier.Opaque;
            s_logFrostErr(_logger, $"D3D/D2D init failed ({ex.Message})", null);
        }

        RebuildWindows();
        _activeTier = RunSelfTestTier();
        s_logInitialized(_logger, _pairs.Count, _activeTier, null);
    }

    public void UpdateSettings(GazeSettings settings)
    {
        _settings = settings;
        if (_isCovered)
            _postToShell(() => RefreshAllFrost(animateIn: false));
    }

    /// <summary>
    /// Hot-path immediate cover (§8.2, INV-4). Shows Layer-0 Cover synchronously first,
    /// then spins up Frost capture &amp; blur without ever delaying coverage.
    /// </summary>
    public double ShowCover(PrivacyReason reason, string? extraSubtitle = null)
    {
        if (_disposed) return 0;
        CancelAnimations();
        _isRevealing = false;
        _isCovered = true;
        _currentReason = reason;

        var sw = Stopwatch.StartNew();
        try
        {
            var preferred = _forcedTier ?? _settings.Overlay.CaptureTier;
            bool tryGlassEntrance = _pipeline != null
                && _settings.Overlay.ActivationAnimation
                && !IsReducedMotion()
                && preferred != CaptureTier.Opaque
                && _pairs.Count > 0;

            if (tryGlassEntrance && TryStartGlassEntrance(extraSubtitle, sw))
                return sw.Elapsed.TotalMilliseconds;

            foreach (var p in _pairs)
            {
                p.Cover.SetFallbackText(_pipeline == null, GetTitle(reason), extraSubtitle ?? GetSubtitle(reason));
                p.Cover.ShowImmediate();
            }
            _zOrderGuard.Start();
            sw.Stop();
            s_logCoverLatency(_logger, sw.Elapsed.TotalMilliseconds, null);
        }
        catch (Exception ex)
        {
            sw.Stop();
            s_logFrostErr(_logger, $"CoverWindow error: {ex.Message}", null);
            OverlayFault?.Invoke(OverlayFaultKind.CoverWindowFailed);
            return sw.Elapsed.TotalMilliseconds;
        }

        // Layer-1 Frost activation (never blocks Layer-0)
        StartFrostOverCover(extraSubtitle);
        return sw.Elapsed.TotalMilliseconds;
    }

    public void UpdateMessage(PrivacyReason reason, string? extraSubtitle = null)
    {
        _currentReason = reason;
        if (!_isCovered || _isRevealing) return;
        foreach (var p in _pairs)
            p.Cover.SetFallbackText(_pipeline == null, GetTitle(reason), extraSubtitle ?? GetSubtitle(reason));
        RefreshAllFrost(animateIn: false, extraSubtitle);
    }

    public void BeginReveal()
    {
        if (_disposed || !_isCovered) return;
        CancelAnimations();
        _isRevealing = true;

        bool reduceMotion = IsReducedMotion() || !_settings.Overlay.RevealAnimation;
        int durationMs = reduceMotion ? 75 : (int)(195 / Math.Clamp(_settings.Overlay.AnimationSpeed, 0.25f, 3.0f));

        // Hide Cover beneath Frost so Frost opacity fade reveals the real desktop (§8.2)
        bool hasVisibleFrost = _pairs.Any(p => p.Frost is { IsVisible: true });
        if (!hasVisibleFrost || durationMs <= 0)
        {
            FinishReveal();
            return;
        }

        foreach (var p in _pairs)
            p.Cover.HideImmediate();

        _animCts = new CancellationTokenSource();
        var ct = _animCts.Token;

        bool allGpu = _pairs.Count > 0 && _pairs.All(p =>
            p.Frost == null || p.Frost.AnimateTransition(p.Frost.CurrentOpacity, 0.0f, 1.0f, reduceMotion ? 1.0f : 1.018f, durationMs));

        if (allGpu)
        {
            _ = AwaitGpuTransitionAsync(durationMs, () => _postToShell(FinishReveal), ct);
        }
        else
        {
            _ = RunOpacityAnimationAsync(1.0f, 0.0f, durationMs, eased: true, ct, onCompleted: () =>
            {
                _postToShell(FinishReveal);
            });
        }
    }

    public void AbortReveal()
    {
        if (_disposed) return;
        CancelAnimations();
        _isRevealing = false;
        _isCovered = true;

        foreach (var p in _pairs)
        {
            p.Cover.ShowImmediate();
            p.Frost?.ResetTransitionImmediate(1.0f, 1.0f);
            p.Frost?.ShowOverCover();
        }
        _zOrderGuard.Start();
    }

    public void HideImmediate(bool animated = false)
    {
        if (animated && _isCovered && !_isRevealing)
        {
            BeginReveal();
            return;
        }

        CancelAnimations();
        StopLiveRefresh();
        _isRevealing = false;
        _isCovered = false;
        _zOrderGuard.Stop();

        foreach (var p in _pairs)
        {
            p.Frost?.ResetTransitionImmediate(1.0f, 1.0f);
            p.Frost?.HideImmediate();
            p.Cover.HideImmediate();
            p.Capture?.Dispose();
            p.Capture = null;
        }
    }

    public void OnDisplayChanged()
    {
        if (_disposed) return;
        RebuildWindows();
        if (_isCovered)
        {
            // §8.6: Newly attached display during protection MUST be covered immediately!
            foreach (var p in _pairs)
                p.Cover.ShowImmediate();
            StartFrostOverCover();
            AssertAllTopmost();
        }
    }

    private void FinishReveal()
    {
        if (_disposed || !_isRevealing) return;
        HideImmediate(animated: false);
        _onRevealCompleted?.Invoke();
    }

    private bool TryStartGlassEntrance(string? extraSubtitle, Stopwatch sw)
    {
        var preferred = _forcedTier ?? _settings.Overlay.CaptureTier;
        var textures = new Vortice.Direct3D11.ID3D11Texture2D?[_pairs.Count];
        string title = GetTitle(_currentReason);
        string? subtitle = extraSubtitle ?? GetSubtitle(_currentReason);

        for (int i = 0; i < _pairs.Count; i++)
        {
            var p = _pairs[i];
            p.Cover.SetFallbackText(false, title, subtitle);
            if (p.Frost == null) return false;

            p.Capture ??= CaptureLadder.CreateForMonitor(p.Info.HMonitor, i, _pipeline!, preferred, _logger);
            _activeTier = p.Capture.ActiveTier;
            var tex = p.Capture.TryAcquireLatestTexture(out _);
            if (tex == null && _activeTier == CaptureTier.Wgc && p.Capture.WaitForReady(20))
                tex = p.Capture.TryAcquireLatestTexture(out _);

            if (tex == null) return false;
            textures[i] = tex;
        }

        const float startOpacity = 0.04f;
        const float startScale = 1.022f;
        int ms = (int)(155 / Math.Clamp(_settings.Overlay.AnimationSpeed, 0.25f, 3.0f));

        for (int i = 0; i < _pairs.Count; i++)
        {
            var f = _pairs[i].Frost!;
            f.ResetTransitionImmediate(startOpacity, startScale);
            f.RenderAndPresent(textures[i], _settings.Overlay, title, subtitle, startOpacity);
            f.ShowOverCover();
            f.AssertTopmost();
        }

        _animCts = new CancellationTokenSource();
        bool allGpu = _pairs.All(p => p.Frost!.AnimateTransition(startOpacity, 1.0f, startScale, 1.0f, ms));
        if (!allGpu)
        {
            CancelAnimations();
            foreach (var p in _pairs)
            {
                p.Cover.ShowImmediate();
                p.Frost?.ResetTransitionImmediate(1.0f, 1.0f);
                p.Frost?.AssertTopmost();
            }
            _zOrderGuard.Start();
            StartLiveRefresh(extraSubtitle);
            sw.Stop();
            s_logCoverLatency(_logger, sw.Elapsed.TotalMilliseconds, null);
            return true;
        }

        _zOrderGuard.Start();
        _ = AwaitGpuTransitionAsync(ms, () => _postToShell(ArmCoverUnderFrost), _animCts.Token);
        StartLiveRefresh(extraSubtitle);
        sw.Stop();
        s_logCoverLatency(_logger, sw.Elapsed.TotalMilliseconds, null);
        return true;
    }

    private void ArmCoverUnderFrost()
    {
        if (_disposed || !_isCovered || _isRevealing) return;
        foreach (var p in _pairs)
        {
            p.Cover.ShowImmediate();
            p.Frost?.AssertTopmost();
        }
    }

    private void StartFrostOverCover(string? extraSubtitle = null)
    {
        if (_pipeline == null) return;
        try
        {
            var preferred = _forcedTier ?? _settings.Overlay.CaptureTier;
            bool needAnimation = _settings.Overlay.ActivationAnimation && !IsReducedMotion();
            float initialOpacity = needAnimation ? 0.06f : 1.0f;

            for (int i = 0; i < _pairs.Count; i++)
            {
                var p = _pairs[i];
                if (p.Frost == null) continue;

                p.Capture ??= CaptureLadder.CreateForMonitor(p.Info.HMonitor, i, _pipeline, preferred, _logger);
                _activeTier = p.Capture.ActiveTier;

                // Try grabbing initial frame right away; if WGC hasn't delivered frame 0 yet, render opaque frost first
                // then refresh immediately once first frame arrives without interrupting active GPU animation.
                var tex = p.Capture.TryAcquireLatestTexture(out _);
                p.Frost.ResetTransitionImmediate(initialOpacity, needAnimation ? 1.024f : 1.0f);
                p.Frost.RenderAndPresent(
                    tex, _settings.Overlay, GetTitle(_currentReason),
                    extraSubtitle ?? GetSubtitle(_currentReason),
                    initialOpacity);
                p.Frost.ShowOverCover();
                p.Frost.AssertTopmost();
            }

            if (needAnimation)
            {
                _animCts = new CancellationTokenSource();
                int ms = (int)(160 / Math.Clamp(_settings.Overlay.AnimationSpeed, 0.25f, 3.0f));
                bool allGpu = _pairs.Count > 0 && _pairs.All(p =>
                    p.Frost == null || p.Frost.AnimateTransition(initialOpacity, 1.0f, 1.024f, 1.0f, ms));
                if (!allGpu)
                    _ = RunOpacityAnimationAsync(initialOpacity, 1.0f, ms, eased: true, _animCts.Token);
            }

            StartLiveRefresh(extraSubtitle);
        }
        catch (Exception ex)
        {
            s_logFrostErr(_logger, ex.Message, null);
            _activeTier = CaptureTier.Opaque;
        }
    }

    private void RefreshAllFrost(bool animateIn, string? extraSubtitle = null)
    {
        if (_pipeline == null || !_isCovered) return;
        foreach (var p in _pairs)
        {
            if (p.Frost == null) continue;
            var tex = p.Capture?.TryAcquireLatestTexture(out _);
            p.Frost.RenderAndPresent(
                tex, _settings.Overlay, GetTitle(_currentReason),
                extraSubtitle ?? GetSubtitle(_currentReason),
                opacity: null);
            if (!p.Frost.IsVisible)
                p.Frost.ShowOverCover();
        }
    }

    private void StartLiveRefresh(string? extraSubtitle)
    {
        StopLiveRefresh();
        int fps = _settings.Overlay.LiveFrostRefreshFps;
        if (fps <= 0 || _activeTier is not (CaptureTier.Wgc or CaptureTier.Dda))
            return;

        int periodMs = Math.Max(33, 1000 / Math.Clamp(fps, 1, 30));
        // Fast 16ms first-frame pickup if WGC wasn't ready at launch, then dirty-gated refresh
        _liveRefreshTimer = new System.Threading.Timer(_ =>
        {
            if (!_isCovered || _isRevealing || _disposed) return;
            _postToShell(() =>
            {
                if (!_isCovered || _isRevealing || _disposed) return;
                foreach (var p in _pairs)
                {
                    if (p.Frost == null || p.Capture == null) continue;
                    var tex = p.Capture.TryAcquireLatestTexture(out bool isNew);
                    if (isNew && tex != null)
                    {
                        p.Frost.RenderAndPresent(
                            tex, _settings.Overlay, GetTitle(_currentReason),
                            extraSubtitle ?? GetSubtitle(_currentReason),
                            opacity: null);
                    }
                }
            });
        }, null, 16, periodMs);
    }

    private void StopLiveRefresh()
    {
        _liveRefreshTimer?.Dispose();
        _liveRefreshTimer = null;
    }

    private static async Task AwaitGpuTransitionAsync(int durationMs, Action onCompleted, CancellationToken ct)
    {
        try
        {
            await Task.Delay(durationMs, ct).ConfigureAwait(false);
            if (!ct.IsCancellationRequested)
                onCompleted();
        }
        catch (OperationCanceledException) { }
    }

    private async Task RunOpacityAnimationAsync(
        float from,
        float to,
        int durationMs,
        bool eased,
        CancellationToken ct,
        Action? onCompleted = null)
    {
        var sw = Stopwatch.StartNew();
        // Scoped 1ms timer resolution only during active short fade/reveal for silky 120 Hz ProMotion-grade fluidity
        bool timerBoosted = TimeBeginPeriod(1) == 0;
        const int stepMs = 8; // ~120 Hz pacing
        try
        {
            while (!ct.IsCancellationRequested)
            {
                float t = Math.Clamp((float)sw.Elapsed.TotalMilliseconds / Math.Max(1, durationMs), 0f, 1f);
                // Smooth quintic deceleration for cover/reveal transitions
                float k = eased ? 1f - MathF.Pow(1f - t, 4f) : t;
                float alpha = from + (to - from) * k;

                _postToShell(() =>
                {
                    if (ct.IsCancellationRequested || _disposed) return;
                    foreach (var p in _pairs)
                        p.Frost?.SetOpacityImmediate(alpha);
                });

                if (t >= 1f) break;
                await Task.Delay(stepMs, ct).ConfigureAwait(false);
            }
            if (!ct.IsCancellationRequested)
                onCompleted?.Invoke();
        }
        catch (OperationCanceledException) { }
        finally
        {
            if (timerBoosted)
                _ = TimeEndPeriod(1);
        }
    }

    [System.Runtime.InteropServices.DllImport("winmm.dll")]
    private static extern uint TimeBeginPeriod(uint uPeriod);

    [System.Runtime.InteropServices.DllImport("winmm.dll")]
    private static extern uint TimeEndPeriod(uint uPeriod);

    private void RebuildWindows()
    {
        var monitors = _monitors.GetMonitors();
        if (_settings.Overlay.MultiMonitor == MultiMonitorBehavior.PrimaryOnly)
            monitors = monitors.Where(m => m.IsPrimary).Take(1).ToList();

        // Dispose excess or recreate cleanly
        foreach (var p in _pairs) p.Dispose();
        _pairs.Clear();

        foreach (var m in monitors)
        {
            var cover = new CoverWindow(m.BoundsPhysical, m.IsPrimary, _excludeFromCapture);
            FrostWindow? frost = null;
            if (_pipeline != null)
            {
                try { frost = new FrostWindow(_pipeline, m.BoundsPhysical, m.DpiX, m.IsPrimary, _excludeFromCapture); }
                catch (Exception ex) { s_logFrostErr(_logger, $"FrostWindow create failed: {ex.Message}", null); }
            }
            _pairs.Add(new MonitorOverlayPair(m, cover, frost));
        }
    }

    private CaptureTier RunSelfTestTier()
    {
        if (_forcedTier.HasValue) return _forcedTier.Value;
        if (_pipeline == null) return CaptureTier.Opaque;
        var preferred = _settings.Overlay.CaptureTier;
        if (preferred == CaptureTier.Opaque) return CaptureTier.Opaque;
        if (_pairs.Count == 0) return CaptureTier.Opaque;

        try
        {
            using var testSess = CaptureLadder.CreateForMonitor(_pairs[0].Info.HMonitor, 0, _pipeline, preferred, _logger);
            return testSess.ActiveTier;
        }
        catch
        {
            return CaptureTier.Opaque;
        }
    }

    private void AssertAllTopmost()
    {
        if (!_isCovered || _disposed) return;
        foreach (var p in _pairs)
        {
            if (!_isRevealing) p.Cover.AssertTopmost();
            p.Frost?.AssertTopmost();
        }
    }

    private string GetTitle(PrivacyReason reason) =>
        _settings.Overlay.MessageStyle == MessageStyle.Discreet && reason != PrivacyReason.Manual
            ? reason.ToDiscreetMessage()
            : reason.ToDescriptiveMessage();

    private string? GetSubtitle(PrivacyReason reason)
    {
        if (reason == PrivacyReason.Manual)
            return $"Press {_settings.System.PrivacyHotkey} to reveal";
        if (reason is PrivacyReason.CameraUnavailable or PrivacyReason.DetectionUnreliable)
            return $"Press {_settings.System.EmergencyHotkey} to pause protection";
        return null;
    }

    private bool IsReducedMotion() => _settings.Overlay.ReduceMotion switch
    {
        ReduceMotion.Always => true,
        ReduceMotion.Never => false,
        _ => IsClientAreaAnimationDisabled(),
    };

    private static bool IsClientAreaAnimationDisabled()
    {
        const uint SPI_GETCLIENTAREAANIMATION = 0x1042;
        return GetClientAreaAnimation(SPI_GETCLIENTAREAANIMATION, 0, out int animEnabled, 0) && animEnabled == 0;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
    private static extern bool GetClientAreaAnimation(uint uiAction, uint uiParam, out int pvParam, uint fWinIni);

    private void CancelAnimations()
    {
        _animCts?.Cancel();
        _animCts?.Dispose();
        _animCts = null;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        CancelAnimations();
        StopLiveRefresh();
        _zOrderGuard.Dispose();
        foreach (var p in _pairs) p.Dispose();
        _pairs.Clear();
        _pipeline?.Dispose();
    }
}

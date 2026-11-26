using System.Diagnostics;
using System.Threading.Channels;
using Gaze.Core;
using Gaze.Core.Config;
using Gaze.Core.Observations;
using Gaze.Ipc.Messages;
using Gaze.Ipc.Preview;
using Gaze.Ipc.Transport;
using Gaze.Vision.Abstractions;
using Gaze.Vision.Pipeline;
using Microsoft.Extensions.Logging;

namespace Gaze.VisionHost;

/// <summary>
/// Orchestrates camera acquisition, VisionPipeline inference, interactive calibration sampling,
/// ACL-protected live preview writes, and numeric-only IPC reporting (§3.2, §6.4, §7.1, §7.7).
/// </summary>
public sealed class VisionWorkerHost : IAsyncDisposable
{
    private readonly ICameraSource _camera;
    private readonly VisionPipeline _pipeline;
    private readonly GazePipeClient _client;
    private readonly SettingsStore _settingsStore;
    private readonly IClock _clock;
    private readonly ILogger _logger;
    private readonly string _manifestHash;
    private readonly GazeSettings _settings;

    private readonly Channel<IpcMessage> _outboundChannel = Channel.CreateBounded<IpcMessage>(
        new BoundedChannelOptions(6)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = false,
        });

    private readonly Lock _previewLock = new();
    private readonly byte[] _previewScratch = new byte[PreviewRingBuffer.MaxFrameBytes];
    private int[] _previewMapX = [];
    private int _previewMapSrcW;
    private int _previewMapDstW;
    private PreviewRingBuffer? _previewRing;
    private int _previewWidth = PreviewRingBuffer.MaxWidth;
    private int _previewHeight = PreviewRingBuffer.MaxHeight;
    private int _previewFpsCap = 30;
    private long _lastPreviewWriteTicks;

    private readonly Lock _calibLock = new();
    private readonly CalibrationSession _calibSession = new();
    private volatile bool _isCalibrating;
    private int _lastFrameWidth = 640;
    private int _lastFrameHeight = 480;
    private long _lastCalibProgressTicks;

    private CalibrationProfile? _calibration;
    private volatile VisionMode _mode = VisionMode.Released;
    private volatile CameraState _cameraState = CameraState.Released;
    private long _hbSeq;
    private long _previewSeq;
    private int _totalDroppedFrames;
    private bool _disposed;

    private readonly SemaphoreSlim _cameraControlLock = new(1, 1);

    private static readonly Action<ILogger, string, Exception?> s_logInfo =
        LoggerMessage.Define<string>(LogLevel.Information, new EventId(110, nameof(VisionWorkerHost)), "{Message}");

    private static readonly Action<ILogger, string, Exception?> s_logWarn =
        LoggerMessage.Define<string>(LogLevel.Warning, new EventId(111, nameof(VisionWorkerHost)), "{Message}");

    public VisionWorkerHost(
        ICameraSource camera,
        VisionPipeline pipeline,
        GazePipeClient client,
        SettingsStore settingsStore,
        IClock clock,
        ILogger logger,
        string manifestHash)
    {
        _camera = camera;
        _pipeline = pipeline;
        _client = client;
        _settingsStore = settingsStore;
        _clock = clock;
        _logger = logger;
        _manifestHash = manifestHash;

        _settings = settingsStore.LoadSettings();
        _calibration = settingsStore.LoadCalibration();
    }

    public VisionMode CurrentMode => _mode;
    public CameraState CurrentCameraState => _cameraState;

    public async Task RunAsync(CancellationTokenSource shutdownCts)
    {
        var ct = shutdownCts.Token;

        _camera.FrameArrived += OnCameraFrameArrived;
        _camera.StateChanged += OnCameraStateChanged;

        try
        {
            await _client.ConnectAsync(
                onMessage: msg => HandleAgentMessageAsync(msg, shutdownCts),
                onDisconnected: () => shutdownCts.Cancel(),
                timeoutMs: 5000,
                ct: ct).ConfigureAwait(false);

            await _client.SendAsync(new HelloMessage
            {
                Pid = Environment.ProcessId,
                ModelManifestHash = _manifestHash,
                Capabilities = ["yunet-2026may", "mediapipe-landmarks-478", "svd-head-pose", "preview-ring-v1", "calibration-v1"],
            }, ct).ConfigureAwait(false);

            var senderTask = Task.Run(() => RunOutboundSenderAsync(ct), CancellationToken.None);

            while (!ct.IsCancellationRequested)
            {
                await SendHeartbeatAsync(ct).ConfigureAwait(false);
                await Task.Delay(500, ct).ConfigureAwait(false);
            }

            _outboundChannel.Writer.TryComplete();
            try { await senderTask.ConfigureAwait(false); } catch { /* ignore on shutdown */ }
        }
        catch (OperationCanceledException)
        {
            // Expected on clean shutdown or parent disconnect
        }
        finally
        {
            _camera.FrameArrived -= OnCameraFrameArrived;
            _camera.StateChanged -= OnCameraStateChanged;
            await StopCameraAndPreviewAsync().ConfigureAwait(false);
        }
    }

    private void OnCameraFrameArrived(object? sender, CameraFrame frame)
    {
        _lastFrameWidth = frame.Width;
        _lastFrameHeight = frame.Height;

        // Write preview frame immediately ONLY when PreviewRingBuffer is open (Calibration/Settings UI active, INV-3)
        WritePreviewFrameIfActive(frame);

        VisionMode mode = _mode;
        bool calibrating = _isCalibrating;
        if (mode == VisionMode.Released && !calibrating)
            return;

        VisionMode evalMode = calibrating ? VisionMode.Alert : mode;
        CameraState camState = _cameraState == CameraState.Degraded ? CameraState.Degraded : CameraState.Streaming;

        // Pass null calibration during neutral/calibration collection so raw head pose angles are measured directly
        CalibrationProfile? activeCal = calibrating ? null : _calibration;

        if (_pipeline.TryProcessFrame(
            frame.RgbData,
            frame.Width,
            frame.Height,
            frame.TimestampTicks,
            frame.FrameSeq,
            camState,
            evalMode,
            activeCal,
            _settings,
            out var obs) && obs != null)
        {
            _totalDroppedFrames += obs.DroppedFrames;
            if (mode != VisionMode.Released)
                _outboundChannel.Writer.TryWrite(new ObservationMessage { Observation = obs });

            if (calibrating)
                ProcessCalibrationSample(obs);
        }
    }

    private void ProcessCalibrationSample(Observation obs)
    {
        CalibrationProgressMessage? progMsg = null;

        lock (_calibLock)
        {
            if (!_isCalibrating || !_calibSession.IsActive)
                return;

            var fb = _calibSession.ProcessObservation(obs);
            bool forceSend = fb.State is CalibrationStepState.Completed or CalibrationStepState.Failed;

            if (forceSend || obs.TimestampTicks - _lastCalibProgressTicks >= TimeSpan.FromMilliseconds(45).Ticks)
            {
                _lastCalibProgressTicks = obs.TimestampTicks;
                progMsg = new CalibrationProgressMessage
                {
                    StepId = fb.StepId,
                    StepState = fb.State.ToString(),
                    Progress = fb.Progress,
                    GoodFrames = fb.GoodFrames,
                    TargetFrames = fb.TargetFrames,
                    CanSkipStep = fb.CanSkip,
                    StatusText = fb.StatusText,
                    Yaw = fb.Yaw,
                    Pitch = fb.Pitch,
                    Quality = fb.Quality,
                    FaceCount = fb.FaceCount,
                    FaceX = fb.FaceX,
                    FaceY = fb.FaceY,
                    FaceW = fb.FaceW,
                    FaceH = fb.FaceH,
                };
            }
        }

        if (progMsg != null)
            _outboundChannel.Writer.TryWrite(progMsg);
    }

    private void WritePreviewFrameIfActive(CameraFrame frame)
    {
        lock (_previewLock)
        {
            if (_previewRing == null) return;

            long minTicks = TimeSpan.TicksPerSecond / Math.Max(1, _previewFpsCap);
            if (_lastPreviewWriteTicks > 0 && (frame.TimestampTicks - _lastPreviewWriteTicks) < minTicks)
                return;

            int dstW = Math.Clamp(_previewWidth, 64, PreviewRingBuffer.MaxWidth);
            int dstH = Math.Clamp(_previewHeight, 48, PreviewRingBuffer.MaxHeight);
            int srcW = frame.Width;
            int srcH = frame.Height;
            var src = frame.RgbData.Span;
            if (srcW <= 0 || srcH <= 0 || src.Length < srcW * srcH * 3) return;

            if (_previewMapSrcW != srcW || _previewMapDstW != dstW || _previewMapX.Length != dstW)
            {
                _previewMapX = new int[dstW];
                float scaleXMap = (float)srcW / dstW;
                for (int x = 0; x < dstW; x++)
                    _previewMapX[x] = Math.Min(srcW - 1, (int)(x * scaleXMap)) * 3;
                _previewMapSrcW = srcW;
                _previewMapDstW = dstW;
            }

            float scaleY = (float)srcH / dstH;
            int srcStride = srcW * 3;
            int dstStride = dstW * 3;

            ref byte sBase = ref System.Runtime.InteropServices.MemoryMarshal.GetReference(src);
            ref byte dBase = ref System.Runtime.InteropServices.MemoryMarshal.GetArrayDataReference(_previewScratch);
            ref int mapX = ref System.Runtime.InteropServices.MemoryMarshal.GetArrayDataReference(_previewMapX);

            for (int y = 0; y < dstH; y++)
            {
                int sy = Math.Min(srcH - 1, (int)(y * scaleY));
                ref byte sRow = ref System.Runtime.CompilerServices.Unsafe.Add(ref sBase, sy * srcStride);
                ref byte dRow = ref System.Runtime.CompilerServices.Unsafe.Add(ref dBase, y * dstStride);
                for (int x = 0; x < dstW; x++)
                {
                    int sx = System.Runtime.CompilerServices.Unsafe.Add(ref mapX, x);
                    int dIdx = x * 3;
                    System.Runtime.CompilerServices.Unsafe.Add(ref dRow, dIdx + 0) = System.Runtime.CompilerServices.Unsafe.Add(ref sRow, sx + 0);
                    System.Runtime.CompilerServices.Unsafe.Add(ref dRow, dIdx + 1) = System.Runtime.CompilerServices.Unsafe.Add(ref sRow, sx + 1);
                    System.Runtime.CompilerServices.Unsafe.Add(ref dRow, dIdx + 2) = System.Runtime.CompilerServices.Unsafe.Add(ref sRow, sx + 2);
                }
            }

            if (_previewRing.TryWriteFrame(++_previewSeq, frame.TimestampTicks, dstW, dstH, dstStride,
                _previewScratch.AsSpan(0, dstH * dstStride)))
            {
                _lastPreviewWriteTicks = frame.TimestampTicks;
            }
        }
    }

    private void OnCameraStateChanged(object? sender, CameraState next)
    {
        _cameraState = next;
        _ = SendHeartbeatAsync(CancellationToken.None);
    }

    private async Task HandleAgentMessageAsync(IpcMessage msg, CancellationTokenSource shutdownCts)
    {
        try
        {
            switch (msg)
            {
                case SetModeMessage setMode:
                    _mode = setMode.Mode;
                    await SyncCameraDesiredStateAsync(shutdownCts.Token).ConfigureAwait(false);
                    await SendHeartbeatAsync(shutdownCts.Token).ConfigureAwait(false);
                    break;

                case SetConfigMessage cfg:
                    ApplyConfig(cfg);
                    break;

                case SelectCameraMessage sel:
                    _settings.System.CameraId = string.IsNullOrWhiteSpace(sel.CameraId) ? null : sel.CameraId;
                    await RestartCameraIfNeededAsync(shutdownCts.Token).ConfigureAwait(false);
                    break;

                case ReleaseCameraMessage:
                    _mode = VisionMode.Released;
                    _isCalibrating = false;
                    await SyncCameraDesiredStateAsync(shutdownCts.Token).ConfigureAwait(false);
                    await SendHeartbeatAsync(shutdownCts.Token).ConfigureAwait(false);
                    break;

                case StartPreviewMessage prev:
                    OpenPreviewRing(prev);
                    await SyncCameraDesiredStateAsync(shutdownCts.Token).ConfigureAwait(false);
                    break;

                case StopPreviewMessage:
                    ClosePreviewRing();
                    await SyncCameraDesiredStateAsync(shutdownCts.Token).ConfigureAwait(false);
                    break;

                case StartCalibrationMessage startCal:
                    await HandleStartCalibrationAsync(startCal.StepId, shutdownCts.Token).ConfigureAwait(false);
                    break;

                case StopCalibrationMessage:
                    ResetCalibrationState();
                    await SyncCameraDesiredStateAsync(shutdownCts.Token).ConfigureAwait(false);
                    break;

                case ShutdownMessage:
                    shutdownCts.Cancel();
                    break;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            s_logWarn(_logger, $"VisionHost failed handling IPC message {msg.GetType().Name}: {ex.Message}", ex);
            await TrySendSafeAsync(new FaultMessage
            {
                Component = "VisionHost",
                ErrorClass = ex.GetType().Name,
                Recoverable = true,
                Detail = ex.Message,
            }, CancellationToken.None).ConfigureAwait(false);
        }
    }

    private async Task HandleStartCalibrationAsync(string stepId, CancellationToken ct)
    {
        if (string.Equals(stepId, "SkipKeyboard", StringComparison.OrdinalIgnoreCase))
        {
            lock (_calibLock)
            {
                _calibSession.SkipKeyboard();
                _isCalibrating = false;
            }
            // Fall through and complete calibration with KeyboardCalibrated = false
            await CompleteCalibrationUnlockedAsync(ct).ConfigureAwait(false);
            return;
        }

        if (string.Equals(stepId, "Complete", StringComparison.OrdinalIgnoreCase))
        {
            await CompleteCalibrationUnlockedAsync(ct).ConfigureAwait(false);
            return;
        }

        lock (_calibLock)
        {
            _calibSession.StartStep(stepId, _clock.MonotonicTicks);
            _isCalibrating = true;
            _lastCalibProgressTicks = 0;
        }

        await SyncCameraDesiredStateAsync(ct).ConfigureAwait(false);
    }

    private async Task CompleteCalibrationUnlockedAsync(CancellationToken ct)
    {
        CalibrationResultMessage res;
        lock (_calibLock)
        {
            if (!_calibSession.HasNeutralSamples)
            {
                res = new CalibrationResultMessage
                {
                    Success = false,
                    ErrorMessage = "Face not visible during center pose capture. Retry calibration.",
                };
            }
            else
            {
                var profile = _calibSession.BuildProfile(_camera.DeviceId, _lastFrameWidth, _lastFrameHeight);
                _settingsStore.SaveCalibration(profile);
                _calibration = profile;
                s_logInfo(_logger, $"Saved CalibrationProfile: Neutral=({profile.Neutral.Yaw:F1},{profile.Neutral.Pitch:F1}) Yaw=[{profile.Envelope.YawMin:F1},{profile.Envelope.YawMax:F1}] Keyboard={profile.KeyboardCalibrated}", null);

                res = new CalibrationResultMessage
                {
                    Success = true,
                    NeutralYaw = profile.Neutral.Yaw,
                    NeutralPitch = profile.Neutral.Pitch,
                    NeutralRoll = profile.Neutral.Roll,
                    YawMin = profile.Envelope.YawMin,
                    YawMax = profile.Envelope.YawMax,
                    PitchMin = profile.Envelope.PitchMin,
                    PitchMax = profile.Envelope.PitchMax,
                    SeatCx = profile.SeatZone.CenterX,
                    SeatCy = profile.SeatZone.CenterY,
                    SeatW = profile.SeatZone.Width,
                    SeatH = profile.SeatZone.Height,
                    FaceScaleMin = profile.FaceScaleRange.Min,
                    FaceScaleMax = profile.FaceScaleRange.Max,
                    BaseBrightness = profile.QualityBaseline.Brightness,
                    BaseSharpness = profile.QualityBaseline.Sharpness,
                    KeyboardCalibrated = profile.KeyboardCalibrated,
                };
            }
            _calibSession.Reset();
            _isCalibrating = false;
        }

        await TrySendSafeAsync(res, ct).ConfigureAwait(false);
        await SyncCameraDesiredStateAsync(ct).ConfigureAwait(false);
    }

    private void ResetCalibrationState()
    {
        lock (_calibLock)
        {
            _calibSession.Reset();
            _isCalibrating = false;
        }
    }

    private void ApplyConfig(SetConfigMessage cfg)
    {
        _settings.Sensitivity.Secondary.MinScore = Math.Clamp(cfg.SecondaryMinScore, 0.2f, 0.95f);
        _settings.Sensitivity.Secondary.DetectionRange = cfg.DetectionRange?.ToLowerInvariant() switch
        {
            "near" => DetectionRange.Near,
            "far" => DetectionRange.Far,
            _ => DetectionRange.Medium,
        };
        _settings.Protection.GazeMode = cfg.GazeMode?.ToLowerInvariant() switch
        {
            "assist" => GazeMode.Assist,
            "strict" => GazeMode.Strict,
            _ => GazeMode.Off,
        };
        _settings.Performance.DetectionFrequency = cfg.FpsLimit switch
        {
            <= 8 => DetectionFrequency.Low,
            <= 12 => DetectionFrequency.Medium,
            >= 18 => DetectionFrequency.High,
            _ => DetectionFrequency.Auto,
        };
        _settings.Performance.BatterySaver = cfg.BatterySaver ? BatterySaverMode.Always : BatterySaverMode.Off;

        if (cfg.ReloadCalibration)
        {
            _calibration = _settingsStore.LoadCalibration();
            s_logInfo(_logger, $"Reloaded CalibrationProfile (valid={_calibration?.IsValid ?? false})", null);
        }
    }

    private async Task SyncCameraDesiredStateAsync(CancellationToken ct)
    {
        bool needCamera = _mode != VisionMode.Released || _isCalibrating || HasPreviewRing();

        await _cameraControlLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (needCamera && !_camera.IsStreaming)
            {
                _pipeline.ResetTracking();
                _cameraState = CameraState.Starting;
                bool ok = await _camera.StartAsync(ct).ConfigureAwait(false);
                if (!ok && _cameraState == CameraState.Starting)
                    _cameraState = CameraState.Lost;
            }
            else if (!needCamera && _camera.IsStreaming)
            {
                await _camera.StopAsync().ConfigureAwait(false);
                _pipeline.ResetTracking();
                _cameraState = CameraState.Released;
            }
        }
        finally
        {
            _cameraControlLock.Release();
        }
    }

    private async Task RestartCameraIfNeededAsync(CancellationToken ct)
    {
        bool needCamera = _mode != VisionMode.Released || _isCalibrating || HasPreviewRing();
        await _cameraControlLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_camera.IsStreaming)
                await _camera.StopAsync().ConfigureAwait(false);
            _pipeline.ResetTracking();
            if (needCamera)
                await _camera.StartAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            _cameraControlLock.Release();
        }
    }

    private void OpenPreviewRing(StartPreviewMessage req)
    {
        if (string.IsNullOrWhiteSpace(req.RingName)) return;
        lock (_previewLock)
        {
            _previewRing?.Dispose();
            _previewRing = PreviewRingBuffer.CreateWriter(req.RingName);
            _previewWidth = Math.Clamp(req.Width, 64, PreviewRingBuffer.MaxWidth);
            _previewHeight = Math.Clamp(req.Height, 48, PreviewRingBuffer.MaxHeight);
            _previewFpsCap = Math.Clamp(req.FpsCap, 1, 60);
            _lastPreviewWriteTicks = 0;
        }
    }

    private void ClosePreviewRing()
    {
        lock (_previewLock)
        {
            _previewRing?.Dispose();
            _previewRing = null;
        }
    }

    private bool HasPreviewRing()
    {
        lock (_previewLock)
            return _previewRing != null;
    }

    private async Task StopCameraAndPreviewAsync()
    {
        ResetCalibrationState();
        ClosePreviewRing();
        try
        {
            await _camera.StopAsync().ConfigureAwait(false);
        }
        catch { /* best-effort release on shutdown */ }
        _cameraState = CameraState.Released;
    }

    private async Task RunOutboundSenderAsync(CancellationToken ct)
    {
        try
        {
            await foreach (var msg in _outboundChannel.Reader.ReadAllAsync(ct).ConfigureAwait(false))
            {
                await TrySendSafeAsync(msg, ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) { }
    }

    private async Task SendHeartbeatAsync(CancellationToken ct)
    {
        long seq = Interlocked.Increment(ref _hbSeq);
        await TrySendSafeAsync(new HeartbeatMessage
        {
            Seq = seq,
            MonotonicTicks = _clock.MonotonicTicks,
            CameraState = _cameraState,
            Mode = _mode,
            DroppedFrames = _totalDroppedFrames,
            CameraName = string.IsNullOrWhiteSpace(_camera.FriendlyName) ? null : _camera.FriendlyName,
        }, ct).ConfigureAwait(false);
    }

    private async Task TrySendSafeAsync(IpcMessage message, CancellationToken ct)
    {
        if (!_client.IsConnected) return;
        try
        {
            await _client.SendAsync(message, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { }
        catch (IOException) { }
        catch (InvalidOperationException) { }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        _outboundChannel.Writer.TryComplete();
        await StopCameraAndPreviewAsync().ConfigureAwait(false);
        _cameraControlLock.Dispose();
    }
}

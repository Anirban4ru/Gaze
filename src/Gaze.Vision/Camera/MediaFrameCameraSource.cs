using System.Buffers;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using Gaze.Core;
using Gaze.Core.Config;
using Gaze.Core.Observations;
using Gaze.Vision.Abstractions;
using Microsoft.Extensions.Logging;
using Windows.Devices.Enumeration;
using Windows.Graphics.Imaging;
using Windows.Media.Capture;
using Windows.Media.Capture.Frames;

namespace Gaze.Vision.Camera;

/// <summary>
/// Production WinRT <see cref="MediaFrameReader"/> camera source (§7.1, §10.2, §13.2, S4):
/// - Pure-Color device priority over compound IR groups
/// - ExclusiveControl -> SharedReadOnly automatic fallback
/// - Pooled zero-churn RGB24 buffers via <see cref="ArrayPool{T}"/>
/// - Hot-plug unplug watcher and frame-stall watchdog with bounded backoff
/// </summary>
public sealed class MediaFrameCameraSource : ICameraSource
{
    private readonly IClock _clock;
    private readonly GazeSettings _settings;
    private readonly ILogger<MediaFrameCameraSource> _logger;
    private readonly CameraWatchdog _watchdog = new();
    private readonly Lock _lifecycleLock = new();

    private MediaCapture? _capture;
    private MediaFrameReader? _reader;
    private DeviceWatcher? _watcher;
    private CancellationTokenSource? _loopCts;
    private Task? _watchdogTask;

    private string _deviceId = "";
    private string _friendlyName = "Default camera";
    private CameraState _state = CameraState.Released;
    private long _frameSeq;
    private int _isRestarting;
    private bool _shouldStream;
    private bool _disposed;

    private static readonly Action<ILogger, string, string, Exception?> s_logStarted =
        LoggerMessage.Define<string, string>(LogLevel.Information, new EventId(6001, nameof(StartAsync)),
            "Camera started: {Name} ({Format})");

    private static readonly Action<ILogger, string, Exception?> s_logWarn =
        LoggerMessage.Define<string>(LogLevel.Warning, new EventId(6002, nameof(MediaFrameCameraSource)), "{Message}");

    public MediaFrameCameraSource(IClock clock, GazeSettings settings, ILogger<MediaFrameCameraSource> logger)
    {
        _clock = clock;
        _settings = settings;
        _logger = logger;
    }

    public string DeviceId => _deviceId;
    public string FriendlyName => _friendlyName;
    public bool IsStreaming => _state is CameraState.Streaming or CameraState.Degraded;

    public event EventHandler<CameraFrame>? FrameArrived;
    public event EventHandler<CameraState>? StateChanged;

    public async Task<bool> StartAsync(CancellationToken ct)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _shouldStream = true;
        _watchdog.ResetBackoff();
        StartDeviceWatcher();
        return await OpenReaderAsync(ct).ConfigureAwait(false);
    }

    private async Task<bool> OpenReaderAsync(CancellationToken ct)
    {
        await CloseReaderOnlyAsync().ConfigureAwait(false);
        SetState(CameraState.Starting);

        if (CameraEnumerator.CheckPrivacyPermission() == CameraAccessState.Denied)
        {
            s_logWarn(_logger, "Windows camera privacy permission is denied.", null);
            SetState(CameraState.Denied);
            return false;
        }

        var devices = await CameraEnumerator.ListCamerasAsync(ct).ConfigureAwait(false);
        var chosen = !string.IsNullOrWhiteSpace(_settings.System.CameraId)
            ? devices.FirstOrDefault(d => string.Equals(d.Id, _settings.System.CameraId, StringComparison.OrdinalIgnoreCase))
              ?? (devices.Count > 0 ? devices[0] : null)
            : (devices.Count > 0 ? devices[0] : null);

        if (chosen == null)
        {
            SetState(CameraState.Lost);
            return false;
        }

        _deviceId = chosen.Id;
        _friendlyName = chosen.DisplayName;

        var group = await MediaFrameSourceGroup.FromIdAsync(chosen.Id).AsTask(ct).ConfigureAwait(false);
        if (group == null)
        {
            SetState(CameraState.Lost);
            return false;
        }

        // Attempt ExclusiveControl first, then SharedReadOnly if camera claimed by another app
        foreach (var sharing in new[] { MediaCaptureSharingMode.ExclusiveControl, MediaCaptureSharingMode.SharedReadOnly })
        {
            MediaCapture? cap = null;
            try
            {
                cap = new MediaCapture();
                var initSettings = new MediaCaptureInitializationSettings
                {
                    SourceGroup = group,
                    SharingMode = sharing,
                    MemoryPreference = MediaCaptureMemoryPreference.Cpu,
                    StreamingCaptureMode = StreamingCaptureMode.Video,
                };
                await cap.InitializeAsync(initSettings).AsTask(ct).ConfigureAwait(false);

                var colorSource = cap.FrameSources.Values.FirstOrDefault(
                    fs => fs.Info.SourceKind == MediaFrameSourceKind.Color);
                if (colorSource == null)
                {
                    cap.Dispose();
                    SetState(CameraState.Lost);
                    return false;
                }

                string chosenFormatDesc = "default";
                if (sharing == MediaCaptureSharingMode.ExclusiveControl)
                {
                    var fmt = CameraEnumerator.SelectPreferredFormat(colorSource, _settings.Performance.CameraResolution);
                    if (fmt != null)
                    {
                        await colorSource.SetFormatAsync(fmt).AsTask(ct).ConfigureAwait(false);
                        chosenFormatDesc = $"{fmt.VideoFormat.Width}x{fmt.VideoFormat.Height} {fmt.Subtype}";
                    }
                }

                // Request native or BGRA8 frame reader with zero backlog (Realtime)
                var reader = await cap.CreateFrameReaderAsync(colorSource).AsTask(ct).ConfigureAwait(false);
                reader.AcquisitionMode = MediaFrameReaderAcquisitionMode.Realtime;
                reader.FrameArrived += OnReaderFrameArrived;

                var startStatus = await reader.StartAsync().AsTask(ct).ConfigureAwait(false);
                if (startStatus != MediaFrameReaderStartStatus.Success)
                {
                    reader.FrameArrived -= OnReaderFrameArrived;
                    reader.Dispose();
                    cap.Dispose();
                    continue;
                }

                _capture = cap;
                _reader = reader;
                _watchdog.Reset(_clock.MonotonicTicks);
                StartWatchdogLoop();
                SetState(CameraState.Streaming);
                s_logStarted(_logger, _friendlyName, $"{chosenFormatDesc} ({sharing})", null);
                return true;
            }
            catch (UnauthorizedAccessException)
            {
                cap?.Dispose();
                SetState(CameraState.Denied);
                return false;
            }
            catch (COMException cex) when ((uint)cex.HResult is 0xC00D3704 or 0x80070020 or 0xC00D3E85)
            {
                cap?.Dispose();
                s_logWarn(_logger, $"Camera busy on {sharing} ({cex.Message}); retrying fallback.", null);
            }
            catch (Exception ex)
            {
                cap?.Dispose();
                s_logWarn(_logger, $"Camera open error on {sharing}: {ex.Message}", null);
            }
        }

        SetState(CameraState.Busy);
        return false;
    }

    private void OnReaderFrameArrived(MediaFrameReader sender, MediaFrameArrivedEventArgs args)
    {
        if (_disposed || !_shouldStream) return;

        using var frameRef = sender.TryAcquireLatestFrame();
        var vmf = frameRef?.VideoMediaFrame;
        if (vmf == null) return;

        SoftwareBitmap? bmp = vmf.SoftwareBitmap;
        if (bmp == null) return;

        int w = bmp.PixelWidth;
        int h = bmp.PixelHeight;
        if (w <= 0 || h <= 0) return;

        int rgbSize = w * h * 3;
        byte[] rgbBuf = ArrayPool<byte>.Shared.Rent(rgbSize);
        bool returned = false;
        try
        {
            if (bmp.BitmapPixelFormat == BitmapPixelFormat.Bgra8)
            {
                int srcSize = w * h * 4;
                byte[] tmp = ArrayPool<byte>.Shared.Rent(srcSize);
                try
                {
                    bmp.CopyToBuffer(tmp.AsBuffer(0, srcSize));
                    PixelConverter.ConvertBgra8ToRgb24(tmp.AsSpan(0, srcSize), w * 4, rgbBuf.AsSpan(0, rgbSize), w, h);
                }
                finally { ArrayPool<byte>.Shared.Return(tmp); }
            }
            else if (bmp.BitmapPixelFormat == BitmapPixelFormat.Rgba8)
            {
                int srcSize = w * h * 4;
                byte[] tmp = ArrayPool<byte>.Shared.Rent(srcSize);
                try
                {
                    bmp.CopyToBuffer(tmp.AsBuffer(0, srcSize));
                    PixelConverter.ConvertRgba8ToRgb24(tmp.AsSpan(0, srcSize), w * 4, rgbBuf.AsSpan(0, rgbSize), w, h);
                }
                finally { ArrayPool<byte>.Shared.Return(tmp); }
            }
            else if (bmp.BitmapPixelFormat == BitmapPixelFormat.Yuy2)
            {
                int srcSize = w * h * 2;
                byte[] tmp = ArrayPool<byte>.Shared.Rent(srcSize);
                try
                {
                    bmp.CopyToBuffer(tmp.AsBuffer(0, srcSize));
                    PixelConverter.ConvertYuy2ToRgb24(tmp.AsSpan(0, srcSize), w * 2, rgbBuf.AsSpan(0, rgbSize), w, h);
                }
                finally { ArrayPool<byte>.Shared.Return(tmp); }
            }
            else if (bmp.BitmapPixelFormat == BitmapPixelFormat.Nv12)
            {
                int srcSize = w * h * 3 / 2;
                byte[] tmp = ArrayPool<byte>.Shared.Rent(srcSize);
                try
                {
                    bmp.CopyToBuffer(tmp.AsBuffer(0, srcSize));
                    PixelConverter.ConvertNv12ToRgb24(tmp.AsSpan(0, srcSize), w, rgbBuf.AsSpan(0, rgbSize), w, h);
                }
                finally { ArrayPool<byte>.Shared.Return(tmp); }
            }
            else
            {
                using var conv = SoftwareBitmap.Convert(bmp, BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore);
                int srcSize = w * h * 4;
                byte[] tmp = ArrayPool<byte>.Shared.Rent(srcSize);
                try
                {
                    conv.CopyToBuffer(tmp.AsBuffer(0, srcSize));
                    PixelConverter.ConvertBgra8ToRgb24(tmp.AsSpan(0, srcSize), w * 4, rgbBuf.AsSpan(0, rgbSize), w, h);
                }
                finally { ArrayPool<byte>.Shared.Return(tmp); }
            }

            long nowTicks = _clock.MonotonicTicks;
            var camHealth = _watchdog.InspectFrame(rgbBuf.AsSpan(0, rgbSize), w, h, nowTicks);
            if (camHealth != _state)
                SetState(camHealth);

            long seq = Interlocked.Increment(ref _frameSeq);
            using var camFrame = new CameraFrame(
                w, h, w * 3, nowTicks, seq,
                new ReadOnlyMemory<byte>(rgbBuf, 0, rgbSize),
                () => ArrayPool<byte>.Shared.Return(rgbBuf));
            returned = true; // CameraFrame.Dispose now owns returning rgbBuf
            FrameArrived?.Invoke(this, camFrame);
        }
        finally
        {
            if (!returned)
                ArrayPool<byte>.Shared.Return(rgbBuf);
        }
    }

    private void StartWatchdogLoop()
    {
        _loopCts?.Cancel();
        _loopCts?.Dispose();
        _loopCts = new CancellationTokenSource();
        var ct = _loopCts.Token;

        _watchdogTask = Task.Run(async () =>
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(500));
            try
            {
                while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
                {
                    if (!_shouldStream || _disposed) break;
                    if (_watchdog.IsStalled(_clock.MonotonicTicks))
                    {
                        s_logWarn(_logger, "Camera frame delivery stalled (> 2s); scheduling restart.", null);
                        SetState(CameraState.Retrying);
                        _ = TryRestartWithBackoffAsync(ct);
                    }
                }
            }
            catch (OperationCanceledException) { }
        }, CancellationToken.None);
    }

    private async Task TryRestartWithBackoffAsync(CancellationToken ct)
    {
        if (Interlocked.CompareExchange(ref _isRestarting, 1, 0) != 0)
            return;

        try
        {
            while (_shouldStream && !_disposed && !ct.IsCancellationRequested)
            {
                var delay = _watchdog.NextBackoffDelay();
                await Task.Delay(delay, ct).ConfigureAwait(false);
                if (!_shouldStream || _disposed) break;

                if (await OpenReaderAsync(ct).ConfigureAwait(false))
                    return;
            }
        }
        catch (OperationCanceledException) { }
        finally
        {
            Interlocked.Exchange(ref _isRestarting, 0);
        }
    }

    private void StartDeviceWatcher()
    {
        if (_watcher != null) return;
        try
        {
            _watcher = DeviceInformation.CreateWatcher(DeviceClass.VideoCapture);
            _watcher.Removed += OnVideoDeviceRemoved;
            _watcher.Added += OnVideoDeviceAdded;
            _watcher.Start();
        }
        catch (Exception ex)
        {
            s_logWarn(_logger, $"DeviceWatcher unavailable: {ex.Message}", null);
        }
    }

    private void OnVideoDeviceRemoved(DeviceWatcher sender, DeviceInformationUpdate args)
    {
        if (_shouldStream && !_disposed && _deviceId.Contains(args.Id, StringComparison.OrdinalIgnoreCase))
        {
            s_logWarn(_logger, "Active camera unplugged; marking Lost.", null);
            SetState(CameraState.Lost);
            if (_loopCts != null)
                _ = TryRestartWithBackoffAsync(_loopCts.Token);
        }
    }

    private void OnVideoDeviceAdded(DeviceWatcher sender, DeviceInformation args)
    {
        if (_shouldStream && !_disposed && _state is CameraState.Lost or CameraState.Retrying)
        {
            if (_loopCts != null)
                _ = TryRestartWithBackoffAsync(_loopCts.Token);
        }
    }

    public async Task StopAsync()
    {
        _shouldStream = false;
        _loopCts?.Cancel();
        if (_watchdogTask != null)
        {
            try { await _watchdogTask.ConfigureAwait(false); } catch { }
            _watchdogTask = null;
        }
        await CloseReaderOnlyAsync().ConfigureAwait(false);
        SetState(CameraState.Released);
    }

    private async Task CloseReaderOnlyAsync()
    {
        MediaFrameReader? r;
        MediaCapture? c;
        lock (_lifecycleLock)
        {
            r = _reader; _reader = null;
            c = _capture; _capture = null;
        }

        if (r != null)
        {
            r.FrameArrived -= OnReaderFrameArrived;
            try { await r.StopAsync().AsTask().ConfigureAwait(false); } catch { }
            r.Dispose();
        }
        c?.Dispose();
    }

    private void SetState(CameraState next)
    {
        if (_state == next) return;
        _state = next;
        StateChanged?.Invoke(this, next);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _shouldStream = false;
        _loopCts?.Cancel();
        _loopCts?.Dispose();
        if (_watcher != null)
        {
            _watcher.Removed -= OnVideoDeviceRemoved;
            _watcher.Added -= OnVideoDeviceAdded;
            try { if (_watcher.Status is DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted) _watcher.Stop(); } catch { }
            _watcher = null;
        }
        lock (_lifecycleLock)
        {
            if (_reader != null) { _reader.FrameArrived -= OnReaderFrameArrived; _reader.Dispose(); _reader = null; }
            _capture?.Dispose(); _capture = null;
        }
        _state = CameraState.Released;
    }
}

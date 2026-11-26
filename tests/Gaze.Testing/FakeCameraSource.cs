using System.Collections.Concurrent;
using Gaze.Core.Observations;
using Gaze.Vision.Abstractions;

namespace Gaze.Testing;

/// <summary>
/// Test-only <see cref="ICameraSource"/> producing synthetic RGB24 frames without hardware (§7.1).
/// Never shipped in release assemblies (§17.5).
/// </summary>
public sealed class FakeCameraSource : ICameraSource
{
    private readonly int _width;
    private readonly int _height;
    private long _frameSeq;

    public string DeviceId { get; }
    public string FriendlyName { get; }
    public bool IsStreaming { get; private set; }
    public CameraState State { get; private set; } = CameraState.Released;

    public event EventHandler<CameraFrame>? FrameArrived;
    public event EventHandler<CameraState>? StateChanged;

    public FakeCameraSource(string deviceId = "fake-cam-0", string friendlyName = "Fake Camera", int width = 640, int height = 480)
    {
        DeviceId = deviceId;
        FriendlyName = friendlyName;
        _width = width;
        _height = height;
    }

    public Task<bool> StartAsync(CancellationToken ct)
    {
        IsStreaming = true;
        SetState(CameraState.Streaming);
        return Task.FromResult(true);
    }

    public Task StopAsync()
    {
        IsStreaming = false;
        SetState(CameraState.Released);
        return Task.CompletedTask;
    }

    public void PushSolidFrame(long timestampTicks, byte r, byte g, byte b)
    {
        if (!IsStreaming) return;
        byte[] buf = new byte[_width * _height * 3];
        for (int i = 0; i < buf.Length; i += 3)
        {
            buf[i] = r; buf[i + 1] = g; buf[i + 2] = b;
        }
        using var frame = new CameraFrame(_width, _height, _width * 3, timestampTicks, ++_frameSeq, buf, static () => { });
        FrameArrived?.Invoke(this, frame);
    }

    public void PushBuffer(long timestampTicks, byte[] rgb24)
    {
        if (!IsStreaming) return;
        using var frame = new CameraFrame(_width, _height, _width * 3, timestampTicks, ++_frameSeq, rgb24, static () => { });
        FrameArrived?.Invoke(this, frame);
    }

    public void SimulateState(CameraState state) => SetState(state);

    private void SetState(CameraState s)
    {
        State = s;
        StateChanged?.Invoke(this, s);
    }

    public void Dispose()
    {
        IsStreaming = false;
    }
}

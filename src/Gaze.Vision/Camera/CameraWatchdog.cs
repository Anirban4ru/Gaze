using Gaze.Core;
using Gaze.Core.Observations;

namespace Gaze.Vision.Camera;

/// <summary>
/// Monitors live frame delivery for stalls, completely black frames, and stuck identical frames (§13.2).
/// Pure deterministic timestamp/checksum checks — zero allocations.
/// </summary>
public sealed class CameraWatchdog
{
    public const int StallTimeoutMs = 2000;
    public const int FrozenFrameThreshold = 45;
    public const int BlackFrameThreshold = 15;

    private long _lastFrameTicks;
    private ulong _lastChecksum;
    private int _identicalCount;
    private int _blackCount;
    private int _reconnectAttempts;

    public int ConsecutiveIdenticalFrames => _identicalCount;
    public int ConsecutiveBlackFrames => _blackCount;

    public void Reset(long nowTicks)
    {
        _lastFrameTicks = nowTicks;
        _lastChecksum = 0;
        _identicalCount = 0;
        _blackCount = 0;
    }

    public CameraState InspectFrame(ReadOnlySpan<byte> rgb24, int width, int height, long nowTicks)
    {
        _lastFrameTicks = nowTicks;
        _reconnectAttempts = 0;

        if (rgb24.Length < width * height * 3 || width <= 0 || height <= 0)
            return CameraState.Degraded;

        // Subsample ~64 evenly distributed pixels (zero full-frame cost)
        int totalPixels = width * height;
        int step = Math.Max(1, totalPixels / 64);
        ulong hash = 14695981039346656037UL;
        long sumLuma = 0;
        int samples = 0;

        for (int p = 0; p < totalPixels; p += step)
        {
            int idx = p * 3;
            byte r = rgb24[idx];
            byte g = rgb24[idx + 1];
            byte b = rgb24[idx + 2];
            sumLuma += (r * 77 + g * 150 + b * 29) >> 8;
            hash ^= (ulong)r | ((ulong)g << 8) | ((ulong)b << 16);
            hash *= 1099511628211UL;
            samples++;
        }

        double meanLuma = samples > 0 ? (double)sumLuma / samples : 0.0;
        if (meanLuma < 2.0)
            _blackCount++;
        else
            _blackCount = 0;

        if (_lastChecksum != 0 && hash == _lastChecksum)
            _identicalCount++;
        else
            _identicalCount = 0;
        _lastChecksum = hash;

        if (_blackCount >= BlackFrameThreshold || _identicalCount >= FrozenFrameThreshold)
            return CameraState.Degraded;

        return CameraState.Streaming;
    }

    public bool IsStalled(long nowTicks)
        => _lastFrameTicks > 0 && IClock.TicksToMs(nowTicks - _lastFrameTicks) > StallTimeoutMs;

    public TimeSpan NextBackoffDelay()
    {
        _reconnectAttempts++;
        int sec = Math.Min(15, 1 << Math.Min(4, _reconnectAttempts - 1));
        return TimeSpan.FromSeconds(sec);
    }

    public void ResetBackoff() => _reconnectAttempts = 0;
}

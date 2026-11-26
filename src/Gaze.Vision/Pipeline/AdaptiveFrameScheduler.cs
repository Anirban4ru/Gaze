using Gaze.Core.Observations;
using Gaze.Vision.Abstractions;

namespace Gaze.Vision.Pipeline;

/// <summary>
/// Allocation-free motion gate (64x36 luma MAD) and mode-driven adaptive inference scheduler (§7.2, §10).
/// Keeps idle CPU low in Stable mode while ramping immediately on motion, suspicion, or Alert transitions.
/// </summary>
public sealed class AdaptiveFrameScheduler : IFrameScheduler
{
    public const int GateWidth = 64;
    public const int GateHeight = 36;

    private readonly byte[] _prevLuma = new byte[GateWidth * GateHeight];
    private readonly byte[] _currLuma = new byte[GateWidth * GateHeight];
    private bool _hasPrevLuma;

    private long _lastInferTicks;
    private long _lastFarSweepTicks;

    public int FpsLimit { get; set; } = 15;
    public bool BatterySaver { get; set; }
    public float MotionThreshold { get; set; } = 0.016f;

    /// <summary>
    /// Computes normalized mean-absolute luma difference against the prior checked frame (0-allocation).
    /// </summary>
    public bool DetectMotion(ReadOnlySpan<byte> rgb24, int width, int height, out float motionEnergy)
    {
        motionEnergy = 0f;
        if (width < GateWidth || height < GateHeight || rgb24.Length < width * height * 3)
            return true;

        int stride = width * 3;
        float stepX = (float)width / GateWidth;
        float stepY = (float)height / GateHeight;
        int sumDiff = 0;

        for (int gy = 0; gy < GateHeight; gy++)
        {
            int sy = Math.Min(height - 1, (int)(gy * stepY));
            var row = rgb24.Slice(sy * stride, stride);
            int gOff = gy * GateWidth;

            for (int gx = 0; gx < GateWidth; gx++)
            {
                int sx = Math.Min(width - 1, (int)(gx * stepX)) * 3;
                byte luma = (byte)((row[sx] * 77 + row[sx + 1] * 150 + row[sx + 2] * 29) >> 8);
                int idx = gOff + gx;
                _currLuma[idx] = luma;
                if (_hasPrevLuma)
                    sumDiff += Math.Abs(luma - _prevLuma[idx]);
            }
        }

        Buffer.BlockCopy(_currLuma, 0, _prevLuma, 0, _currLuma.Length);
        if (!_hasPrevLuma)
        {
            _hasPrevLuma = true;
            motionEnergy = 1f;
            return true;
        }

        motionEnergy = (float)sumDiff / (_currLuma.Length * 255f);
        return motionEnergy >= MotionThreshold;
    }

    public bool ShouldInfer(long timestampTicks, bool hasMotion, VisionMode mode)
    {
        if (_lastInferTicks == 0 || timestampTicks <= _lastInferTicks)
            return true;

        double elapsedMs = (double)(timestampTicks - _lastInferTicks) / TimeSpan.TicksPerMillisecond;
        double minByFps = 1000.0 / Math.Clamp(FpsLimit, 1, 30);

        double modeTargetMs = mode switch
        {
            VisionMode.Alert => 33.0,
            VisionMode.Active => hasMotion ? 45.0 : 90.0,
            VisionMode.Away => hasMotion ? 110.0 : 300.0,
            _ => hasMotion ? 90.0 : 450.0, // Stable: ~2.2 Hz still scan, ~11 Hz immediate ramp on motion
        };

        double requiredMs = Math.Max(minByFps, modeTargetMs);
        if (BatterySaver) requiredMs *= 1.45;

        return elapsedMs >= requiredMs;
    }

    public bool ShouldFarSweep(long timestampTicks, VisionMode mode)
    {
        if (_lastFarSweepTicks == 0 || timestampTicks <= _lastFarSweepTicks)
            return true;

        double elapsedMs = (double)(timestampTicks - _lastFarSweepTicks) / TimeSpan.TicksPerMillisecond;
        double intervalMs = mode switch
        {
            VisionMode.Alert => 550.0,
            VisionMode.Active => 750.0,
            _ => 1100.0,
        };
        if (BatterySaver) intervalMs *= 1.5;

        return elapsedMs >= intervalMs;
    }

    public void MarkInferred(long timestampTicks, bool didFarSweep)
    {
        _lastInferTicks = timestampTicks;
        if (didFarSweep)
            _lastFarSweepTicks = timestampTicks;
    }

    public void Reset()
    {
        _hasPrevLuma = false;
        _lastInferTicks = 0;
        _lastFarSweepTicks = 0;
    }
}

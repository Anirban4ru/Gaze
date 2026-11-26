namespace Gaze.Vision.Geometry;

/// <summary>
/// 1€ adaptive low-pass filter (§7.5) eliminating landmark jitter at rest while preserving crisp response to quick turns.
/// </summary>
public sealed class OneEuroFilter
{
    private readonly float _minCutoff;
    private readonly float _beta;
    private readonly float _dCutoff;

    private bool _initialized;
    private long _lastTicks;
    private float _xPrev;
    private float _dxPrev;

    public OneEuroFilter(float minCutoff = 1.2f, float beta = 0.04f, float dCutoff = 1.0f)
    {
        _minCutoff = minCutoff;
        _beta = beta;
        _dCutoff = dCutoff;
    }

    public void Reset()
    {
        _initialized = false;
        _lastTicks = 0;
        _xPrev = 0f;
        _dxPrev = 0f;
    }

    public float Filter(float x, long monotonicTicks)
    {
        if (!_initialized)
        {
            _initialized = true;
            _lastTicks = monotonicTicks;
            _xPrev = x;
            _dxPrev = 0f;
            return x;
        }

        double dtSec = Math.Max(0.001, (double)(monotonicTicks - _lastTicks) / TimeSpan.TicksPerSecond);
        _lastTicks = monotonicTicks;

        float dx = (x - _xPrev) / (float)dtSec;
        float edx = ExponentialSmooth(dx, _dxPrev, Alpha((float)dtSec, _dCutoff));
        float cutoff = _minCutoff + _beta * MathF.Abs(edx);
        float xHat = ExponentialSmooth(x, _xPrev, Alpha((float)dtSec, cutoff));

        _xPrev = xHat;
        _dxPrev = edx;
        return xHat;
    }

    private static float Alpha(float dt, float cutoff)
    {
        float tau = 1.0f / (2.0f * MathF.PI * MathF.Max(0.01f, cutoff));
        return 1.0f / (1.0f + tau / dt);
    }

    private static float ExponentialSmooth(float x, float prev, float alpha)
        => alpha * x + (1.0f - alpha) * prev;
}

public sealed class OneEuroPoseFilter
{
    private readonly OneEuroFilter _yaw = new(1.6f, 0.08f);
    private readonly OneEuroFilter _pitch = new(1.6f, 0.08f);
    private readonly OneEuroFilter _roll = new(1.2f, 0.04f);

    public (float Yaw, float Pitch, float Roll) Filter(float yaw, float pitch, float roll, long monotonicTicks)
        => (_yaw.Filter(yaw, monotonicTicks),
            _pitch.Filter(pitch, monotonicTicks),
            _roll.Filter(roll, monotonicTicks));

    public void Reset()
    {
        _yaw.Reset();
        _pitch.Reset();
        _roll.Reset();
    }
}

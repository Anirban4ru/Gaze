using Gaze.Core;

namespace Gaze.Testing;

/// <summary>
/// Deterministic fake monotonic clock for unit, property, and integration tests (§16.2).
/// Never uses wall-clock or Thread.Sleep.
/// </summary>
public sealed class FakeClock : IClock
{
    private long _ticks;

    public FakeClock(long initialMs = 1_000_000)
    {
        _ticks = IClock.MsToTicks(initialMs);
    }

    public long MonotonicTicks => _ticks;
    public long MonotonicMs => IClock.TicksToMs(_ticks);

    public void AdvanceMs(long ms)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(ms);
        _ticks += IClock.MsToTicks(ms);
    }

    public void Advance(TimeSpan duration) => AdvanceMs((long)duration.TotalMilliseconds);
}

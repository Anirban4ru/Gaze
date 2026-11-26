namespace Gaze.Core;

/// <summary>
/// Production clock using <see cref="System.Diagnostics.Stopwatch"/> for monotonic time.
/// </summary>
public sealed class SystemClock : IClock
{
    private static readonly long s_freq = System.Diagnostics.Stopwatch.Frequency;

    public long MonotonicTicks =>
        (long)(System.Diagnostics.Stopwatch.GetTimestamp() * 10_000_000.0 / s_freq);
}

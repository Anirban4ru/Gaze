namespace Gaze.Core;

/// <summary>
/// Abstracts time for testability. The engine never calls DateTime.UtcNow or Stopwatch directly.
/// </summary>
public interface IClock
{
    /// <summary>Monotonic timestamp in 100ns ticks (compatible with TimeSpan.Ticks units).</summary>
    long MonotonicTicks { get; }

    static long TicksToMs(long ticks) => ticks / 10_000L;
    static long MsToTicks(long ms) => ms * 10_000L;
}

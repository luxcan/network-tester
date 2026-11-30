namespace NetworkTester.Engine.Timing;

/// <summary>
/// Monotonic nanoseconds over <see cref="TimeProvider.GetTimestamp"/> (the Stopwatch on the real provider), measured
/// from a process-local origin taken at construction. The conversion never multiplies raw ticks by 10⁹ (PRP 09 G1:
/// that overflows after about 15 minutes of uptime at 10 MHz).
/// </summary>
public sealed class TimeProviderMonotonicClock : IMonotonicClock
{
    private const long NanosecondsPerSecond = 1_000_000_000;

    private readonly TimeProvider _time;
    private readonly long _frequency;
    private readonly long _origin;

    public TimeProviderMonotonicClock(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        _time = timeProvider;
        _frequency = timeProvider.TimestampFrequency;
        _origin = timeProvider.GetTimestamp();
    }

    public long NowNs() => ToNanoseconds(_time.GetTimestamp() - _origin, _frequency);

    /// <summary>Ticks at <paramref name="frequency"/> per second → ns, exact, without overflow for any uptime.</summary>
    internal static long ToNanoseconds(long ticks, long frequency) =>
        (ticks / frequency * NanosecondsPerSecond) + (ticks % frequency * NanosecondsPerSecond / frequency);
}

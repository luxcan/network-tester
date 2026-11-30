namespace NetworkTester.Domain.Latency;

/// <summary>Conversions of monotonic nanosecond intervals (CLAUDE.md Measurement: wall clock is a label only).</summary>
internal static class Nanoseconds
{
    public const long PerMillisecond = 1_000_000;
    public const long PerSecond = 1_000_000_000;
    public const long PerMinute = 60 * PerSecond;
    public const long PerMicrosecond = 1_000;

    public static double ToMs(long ns) => ns / (double)PerMillisecond;

    public static TimeSpan ToTimeSpan(long ns) => TimeSpan.FromTicks(ns / TimeSpan.NanosecondsPerTick);

    /// <summary>The wall-clock label of a moment <paramref name="elapsedNs"/> after <paramref name="startUtc"/>.</summary>
    public static DateTimeOffset Label(DateTimeOffset startUtc, long elapsedNs) => startUtc + ToTimeSpan(elapsedNs);

    /// <summary>Microseconds rounded half-up, the unit of <see cref="Statistics.LogHistogram"/>.</summary>
    public static long ToMicroseconds(long ns) => (ns + (PerMicrosecond / 2)) / PerMicrosecond;
}

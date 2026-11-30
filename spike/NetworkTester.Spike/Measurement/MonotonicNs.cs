using System.Diagnostics;

namespace NetworkTester.Spike.Measurement;

/// <summary><see cref="Stopwatch"/> ticks as nanoseconds with integer maths only (never double).</summary>
internal static class MonotonicNs
{
    private static readonly long s_frequency = Stopwatch.Frequency;
    private static readonly long s_nsPerTick = 1_000_000_000L % s_frequency == 0 ? 1_000_000_000L / s_frequency : 0;

    public static long Now()
    {
        var ticks = Stopwatch.GetTimestamp();
        return s_nsPerTick != 0 ? ticks * s_nsPerTick : (long)((Int128)ticks * 1_000_000_000L / s_frequency);
    }
}

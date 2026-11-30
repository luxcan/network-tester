using NetworkTester.Domain;
using NetworkTester.Domain.Specs;

namespace NetworkTester.Engine.Monitoring;

/// <summary>
/// When monitoring's 1 h segments start and end (PRP 14 G1, G3): the first one on the next wall-clock minute boundary
/// (at least 7 s away, so its TestRequest and Start fit before it) plus the pair's random phase offset; every segment
/// ends on the next whole hour plus the same offset, so it lasts whole minutes, its probe count is exact and the next
/// segment's first probe follows the last one by one interval (no missing probe at the boundary). Chunk <c>n</c> of a
/// segment is then wall minute <c>start + n</c>.
/// </summary>
internal static class MonitoringSegmentPlanner
{
    private const long NanosecondsPerSecond = 1_000_000_000;

    /// <summary>The pair's random phase: 0 ≤ phase &lt; one probe interval, fixed for the monitor's life.</summary>
    public static TimeSpan RandomPhase(int ratePps, Random random)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(ratePps);
        ArgumentNullException.ThrowIfNull(random);
        var nanoseconds = random.NextInt64(0, NanosecondsPerSecond / ratePps);
        return TimeSpan.FromTicks(nanoseconds / TimeSpan.NanosecondsPerTick);
    }

    public static DateTimeOffset FirstStart(DateTimeOffset nowUtc, TimeSpan phase)
    {
        var boundary = MinuteRollupBuilder.MinuteOf(nowUtc).AddMinutes(1) + phase;
        while (boundary - nowUtc < NetworkTesterDefaults.MonitoringFirstStartMinLead)
        {
            boundary = boundary.AddMinutes(1);
        }

        return boundary;
    }

    /// <summary>The next whole hour (plus the phase) after <paramref name="startUtc"/>: at most 1 h, at least 1 min.</summary>
    public static DateTimeOffset SegmentEnd(DateTimeOffset startUtc, TimeSpan phase)
    {
        var u = (startUtc - phase).ToUniversalTime();
        var hour = new DateTimeOffset(u.Year, u.Month, u.Day, u.Hour, 0, 0, TimeSpan.Zero);
        return hour.Add(NetworkTesterDefaults.MonitoringSegmentLength) + phase;
    }

    /// <summary>Monitoring's echo (M-22): 72 B small probes only, fixed schedule, warm-up on the first segment only.</summary>
    public static UdpEchoSpec SpecFor(int ratePps, DateTimeOffset startUtc, DateTimeOffset endUtc, bool firstSegment)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(ratePps);
        if (endUtc <= startUtc)
        {
            throw new ArgumentOutOfRangeException(nameof(endUtc), "A segment ends after it starts.");
        }

        return new UdpEchoSpec(
            ratePps,
            NetworkTesterDefaults.MonitoringProbeBytes,
            NetworkTesterDefaults.MonitoringProbeBytes,
            LargeEvery: 0,
            endUtc - startUtc,
            firstSegment ? NetworkTesterDefaults.EchoWarmupProbes : 0,
            NetworkTesterDefaults.EchoLateThreshold,
            ProbeSchedule.Fixed,
            NetworkTesterDefaults.EchoDscp,
            MeasureUnderLoad: false);
    }
}

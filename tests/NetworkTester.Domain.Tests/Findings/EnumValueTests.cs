using NetworkTester.Domain.Badges;
using NetworkTester.Domain.Findings;
using NetworkTester.Domain.Verdicts;

namespace NetworkTester.Domain.Tests.Findings;

/// <summary>The numbers are stored in BadgesJson / FindingsJson: a reorder would rewrite history (PRP 04 G10).</summary>
public class EnumValueTests
{
    [Fact]
    public void FindingCodeAndBadgeKind_ValuesPinned()
    {
        Pairs<FindingCode>().Should().Equal(
            ("CallsVerdict", 1), ("LossBurst", 2), ("LossDirection", 3), ("DirectionalDelayRise", 4), ("LevelShift", 5),
            ("SteadyHour", 6), ("LargePacketsLost", 7), ("PathMtu", 8), ("Bufferbloat", 9), ("ThroughputReachedRate", 10),
            ("WindowLimited", 11), ("StreamsEven", 12), ("EcmpSuspect", 13), ("AboveContract", 14), ("HostLimit", 15),
            ("OtherTraffic", 16), ("AdapterInPath", 17), ("Unreachable", 18), ("NotRunning", 19), ("StoppedAppClosed", 20),
            ("ConnectFailures", 21), ("SynRetransmitted", 22), ("BadgeEcho", 23));
        Pairs<BadgeKind>().Should().Equal(
            ("CpuBound", 1), ("LocalNicLimit", 2), ("AdapterType", 3), ("ScheduleDrift", 4), ("TooFewSamples", 5),
            ("ResponderBusy", 6), ("HostReceiveDrops", 7), ("NearInstrumentFloor", 8), ("AboveLinkSpeed", 9), ("EcmpLag", 10),
            ("TimeStep", 11), ("MinimisedOrLocked", 12), ("TcpStatsUnavailable", 13), ("ImpossibleNumbers", 14));
        Pairs<CallsMetric>().Should().Equal(
            ("Loss", 1), ("Gap", 2), ("RttP95", 3), ("Pdv", 4), ("ForwardJitter", 5), ("ReverseJitter", 6));
    }

    private static (string Name, int Value)[] Pairs<T>()
        where T : struct, Enum =>
        [.. Enum.GetValues<T>().Select(v => (v.ToString(), Convert.ToInt32(v, System.Globalization.CultureInfo.InvariantCulture)))];
}

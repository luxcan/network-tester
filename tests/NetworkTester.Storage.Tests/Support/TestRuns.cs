using NetworkTester.Domain.Badges;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Findings;
using NetworkTester.Domain.Latency;
using NetworkTester.Domain.Mtu;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Specs;
using NetworkTester.Domain.Statistics;
using NetworkTester.Domain.Throughput;
using NetworkTester.Domain.Verdicts;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Storage.Tests.Support;

/// <summary>Runs with every stored part filled, for round-trip tests (placeholder names HQ, Branch-02, a.lee).</summary>
internal static class TestRuns
{
    public static readonly DeviceId Peer = new(Guid.Parse("3f2b8c1e-5d4a-4e7f-9a1b-2c3d4e5f6a7b"));

    public static UdpEchoSpec Echo { get; } = UdpEchoSpec.Default(TimeSpan.FromSeconds(30));

    public static TcpConnectSpec Connect { get; } = TcpConnectSpec.Default(TimeSpan.FromSeconds(1));

    public static TcpThroughputSpec Throughput { get; } = new(
        TestDirection.InitiatorToResponder, 50, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(2), 4, 128 * 1024, null);

    public static PathMtuSpec Mtu { get; } = PathMtuSpec.Default(TestDirection.ResponderToInitiator, IpVersion.IPv4, null);

    /// <summary>A Commission link run with all four spec kinds, a full summary, badges, findings and a verdict.</summary>
    public static Run Full(DateTimeOffset? startedUtc = null, ProfileKind profile = ProfileKind.CommissionLink) => new()
    {
        Id = RunId.New(),
        PeerId = Peer,
        Profile = profile,
        Plan = new RunPlan(
            profile,
            [
                new PhasePlan(PhaseKind.Latency, "Latency", "Latency", "30 s", [Echo], Concurrent: false),
                new PhasePlan(PhaseKind.ConnectTime, "Connect time", "Connect", "10 tries", [Connect], Concurrent: false),
                new PhasePlan(PhaseKind.ThroughputForward, "HQ → Branch-02", "HQ → Branch-02", "50 Mbit/s", [Throughput, Echo], Concurrent: true),
                new PhasePlan(PhaseKind.FindMtu, "Find MTU", "MTU", "both ways", [Mtu], Concurrent: false),
            ],
            TimeSpan.FromSeconds(105),
            TotalIsApproximate: true,
            IsHeavy: true),
        Granted = [Echo, Connect, Throughput, Mtu],
        ProtocolVersion = 1,
        StartedUtc = startedUtc ?? TestTimes.Start,
        EndedUtc = (startedUtc ?? TestTimes.Start) + TimeSpan.FromSeconds(100),
        StartedBy = new ReportedUser("a.lee", "HQ"),
        Outcome = RunOutcome.Completed,
        Phases =
        [
            new PhaseProgress(PhaseKind.Latency, "Latency", PhaseState.Done, "12.4 ms"),
            new PhaseProgress(PhaseKind.FindMtu, "MTU", PhaseState.NotRun, string.Empty),
        ],
        Summary = Summary(),
        Badges = [new TrustBadge(BadgeKind.ScheduleDrift, Level.Amber, "Schedule drift on HQ", BadgeSide.Local)],
        Findings = [new Finding(FindingCode.CallsVerdict, Level.Green, "Good for calls.")],
        ThresholdsUsed = CallsThresholds.Provisional,
        Verdict = new CallsVerdict(true, Level.Green, null, "Good for calls: 12.4 ms median, no loss", [], ["jitter not judged: too few samples"]),
        Label = "after the router swap",
        Notes = null,
        IsInitiator = true,
    };

    public static RunSummary Summary()
    {
        var histogram = new LogHistogram();
        histogram.Record(12_400);
        histogram.Record(13_100);
        var small = new RttStats(11.2, 12.4, 12.6, PercentileValue.Of(14.1), PercentileValue.TooFew, 18.9, PercentileValue.Of(2.4), 1450, 12.7);
        var loss = new LossSummary(1500, 1497, 3, 0, 1, 2, 1, 0, 1, 3, 120.5, 2, 1,
            [new LossEpisode(TestTimes.Start.AddSeconds(5), TestTimes.Start.AddSeconds(6), 3, 120.5, TestDirection.InitiatorToResponder)]);
        var latency = new LatencySummary(
            small, null, loss, null,
            new JitterSummary(0.8, 2.1, 0.9, PercentileValue.Of(-1.5), PercentileValue.TooFew, 1449),
            new DirectionalDelaySummary(0.4, PercentileValue.Of(0.2), PercentileValue.Of(0.9), 3.5, TestTimes.Start.AddSeconds(9),
                0.5, PercentileValue.Of(0.3), PercentileValue.TooFew, null, null, 1),
            histogram.ToBytes(), 5, 0, 0, 0, 1500, false, false, false, true,
            new LevelShift(11.2, 14.0, TestTimes.Start.AddMinutes(10)),
            TestTimes.Start, TimeSpan.FromSeconds(30));
        var stream = new StreamTcpStats(0, 12_500, 1_000, 5_000_000, 64_000, "cubic");
        return new RunSummary
        {
            Latency = latency,
            Connect = new ConnectTimeSummary(10, 9, 11.0, 12.0, PercentileValue.TooFew, 30.0, 1, 0, 0, 1),
            Throughput = new ThroughputSummary(
                new DirectionThroughput(TestDirection.InitiatorToResponder, 48.2, 47.0, 49.5, [12.1, 12.0], [stream], 0.1, 12.5, "cubic", 48.2, 1.01, 50, true, false, false),
                new DirectionThroughput(TestDirection.ResponderToInitiator, 47.1, null, null, [], [], null, null, null, null, null, 50, false, true, true)),
            UnderLoad = new LoadedLatencySummary(12.4, PercentileValue.Of(14.1), 18.4, PercentileValue.Of(22.0), 6.0, BufferbloatGrade.Good, loss,
                null, PercentileValue.None, null, null, null, 12.6, 0),
            Mtu = new MtuSummary(IpVersion.IPv4, 1500, 1420, 1472, 1392, null, true, null, false),
        };
    }

    public static SampleChunk Chunk(RunId runId, SampleChunkKind kind, int index, DateTimeOffset endUtc, params byte[] payload) =>
        new(runId, kind, index, endUtc - TimeSpan.FromHours(1), endUtc, payload.Length, payload);
}

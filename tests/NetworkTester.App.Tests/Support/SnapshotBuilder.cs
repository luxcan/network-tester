using NetworkTester.Domain.Badges;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Findings;
using NetworkTester.Domain.HostMetrics;
using NetworkTester.Domain.Latency;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Specs;
using NetworkTester.Domain.Statistics;
using NetworkTester.Domain.Throughput;
using NetworkTester.Engine.Runs;
using NetworkTester.Tests.Shared;

namespace NetworkTester.App.Tests.Support;

/// <summary>
/// RunDetail.dc.html's data as <see cref="RunSnapshot"/>s: HQ ↔ Branch-02, started by a.lee at 09:12 (<see cref="TestTimes.Start"/>),
/// the Commission link running / completed / stopped states, a failed run and the other profiles. Tests vary them with <c>with</c>.
/// </summary>
internal static class SnapshotBuilder
{
    public const string Local = "HQ";
    public const string Peer = "Branch-02";

    public static readonly ReportedUser StartedBy = new("a.lee", Local);

    public static RunSnapshot CommissionRunning(DeviceId peer) => Base(peer, ProfileKind.CommissionLink) with
    {
        Elapsed = TimeSpan.FromSeconds(78),
        EstimatedTotal = TimeSpan.FromSeconds(105),
        ProgressFraction = 78 / 105.0,
        Phases =
        [
            Phase(PhaseKind.Connecting, "Connecting", PhaseState.Done, "0.2 s"),
            Phase(PhaseKind.ConnectTime, "Connect time", PhaseState.Done, "12.8 ms"),
            Phase(PhaseKind.Latency, "Latency", PhaseState.Done, "12.4 ms p50"),
            Phase(PhaseKind.FindMtu, "Find MTU", PhaseState.Done, "1,400 B"),
            Phase(PhaseKind.ThroughputForward, "HQ → Branch-02", PhaseState.Current, "6 of 10 s"),
            Phase(PhaseKind.ThroughputReverse, "Branch-02 → HQ", PhaseState.Waiting, string.Empty),
            Phase(PhaseKind.LatencyAfterLoad, "Latency after load", PhaseState.Waiting, string.Empty),
            Phase(PhaseKind.Saving, "Saving", PhaseState.Waiting, string.Empty),
        ],
        Findings =
        [
            new(FindingCode.CallsVerdict, Level.Green, "Idle latency is good for calls so far."),
            new(FindingCode.CallsVerdict, Level.Green, "Large packets pass both ways (path MTU 1,400 B)."),
            new(FindingCode.CallsVerdict, Level.Amber, "Latency under load is +6 ms so far; final verdict when the load ends."),
        ],
        RttSeconds = [.. IdleSeconds(), .. LoadedSeconds(6)],
        ThroughputSeconds = [.. Forward(8)],
        Summary = new RunSummary { Latency = Latency(PercentileValue.Of(18.9)) },
        IsLive = true,
    };

    public static RunSnapshot CommissionCompleted(DeviceId peer) => Base(peer, ProfileKind.CommissionLink) with
    {
        Outcome = RunOutcome.Completed,
        Elapsed = TimeSpan.FromSeconds(120),
        EstimatedTotal = TimeSpan.FromSeconds(105),
        ProgressFraction = 1,
        Label = "Before QoS change",
        Notes = "Baseline before the carrier enables QoS on 2 Dec.",
        Phases =
        [
            Phase(PhaseKind.Connecting, "Connecting", PhaseState.Done, "0.2 s"),
            Phase(PhaseKind.ConnectTime, "Connect time", PhaseState.Done, "12.8 ms"),
            Phase(PhaseKind.Latency, "Latency", PhaseState.Done, "12.4 ms p50"),
            Phase(PhaseKind.FindMtu, "Find MTU", PhaseState.Done, "1,400 B"),
            Phase(PhaseKind.ThroughputForward, "HQ → Branch-02", PhaseState.Done, "399 Mbit/s"),
            Phase(PhaseKind.ThroughputReverse, "Branch-02 → HQ", PhaseState.Done, "398 Mbit/s"),
            Phase(PhaseKind.LatencyAfterLoad, "Latency after load", PhaseState.Done, "12.5 ms"),
            Phase(PhaseKind.Saving, "Saving", PhaseState.Done, "both devices"),
        ],
        Findings =
        [
            new(FindingCode.CallsVerdict, Level.Green, "Good for calls when idle: p95 14.1 ms, 1 of 2,900 lost, no gap over 20 ms."),
            new(FindingCode.CallsVerdict, Level.Green, "Large packets pass both ways (path MTU 1,400 B): no tunnel fragmentation problem."),
            new(FindingCode.CallsVerdict, Level.Green, "Latency rises only 6 ms under load: no bufferbloat."),
            new(FindingCode.CallsVerdict, Level.Green, "Throughput reached the chosen 400 Mbit/s both ways, all 4 streams even: no bad link member."),
            new(FindingCode.CallsVerdict, Level.Green, "Neither PC was the limit: busiest core under 50 %, network card under 50 %, no drops."),
        ],
        RttSeconds = [.. IdleSeconds(), .. LoadedSeconds(16)],
        ThroughputSeconds = [.. Forward(12), .. Reverse(12)],
        Summary = new RunSummary
        {
            Latency = Latency(PercentileValue.Of(18.9)),
            Throughput = new ThroughputSummary(
                Direction(TestDirection.InitiatorToResponder, 399, [101, 99, 100, 99]),
                Direction(TestDirection.ResponderToInitiator, 398, [100, 99, 100, 99])),
        },
        IsLive = false,
    };

    /// <summary>Stopped by a.lee during the forward direction: that phase "stopped", the rest "not run".</summary>
    public static RunSnapshot CommissionStopped(DeviceId peer)
    {
        var running = CommissionRunning(peer);
        return running with
        {
            Outcome = RunOutcome.StoppedByUser("a.lee", running.Elapsed),
            IsLive = false,
            Phases =
            [
                .. running.Phases.Select(p => p.State switch
                {
                    PhaseState.Current => p with { State = PhaseState.Stopped, ValueText = "stopped" },
                    PhaseState.Waiting => p with { State = PhaseState.NotRun, ValueText = "not run" },
                    _ => p,
                }),
            ],
        };
    }

    public static RunSnapshot Failed(DeviceId peer) => CommissionStopped(peer) with { Outcome = RunOutcome.Failed("app closed at Branch-02") };

    /// <summary>A plain run of <paramref name="profile"/>: idle seconds, a forward and reverse direction for the heavy ones.</summary>
    public static RunSnapshot ForProfile(DeviceId peer, ProfileKind profile, bool running)
    {
        var heavy = profile is ProfileKind.Throughput or ProfileKind.CommissionLink;
        return Base(peer, profile) with
        {
            Outcome = running ? RunOutcome.Running : RunOutcome.Completed,
            Request = new RunRequest(peer, profile, profile is ProfileKind.Latency or ProfileKind.CommissionLink ? TimeSpan.FromMinutes(1) : null,
                heavy ? 400 : null, heavy ? TimeSpan.FromSeconds(10) : null, StartedBy),
            RttSeconds = profile == ProfileKind.Throughput ? [] : IdleSeconds(),
            ThroughputSeconds = heavy ? [.. Forward(12), .. Reverse(12)] : [],
            IsLive = running,
        };
    }

    public static LatencySummary Latency(PercentileValue p99) => new(
        new RttStats(11.9, 12.4, 12.6, PercentileValue.Of(14.1), p99, 21.0, PercentileValue.Of(2.2), 2610, 12.7),
        new RttStats(12.8, 13.1, 13.2, PercentileValue.Of(14.9), PercentileValue.TooFew, 15.2, PercentileValue.TooFew, 290, 13.2),
        Loss(sent: 2900, lost: 1, gapMs: 20),
        Loss(sent: 290, lost: 0, gapMs: 0),
        new JitterSummary(0.9, 2.4, 0.8, PercentileValue.Of(-1.5), PercentileValue.Of(2.0), 2600),
        null,
        [],
        10,
        0,
        0,
        0,
        null,
        NoEchoes: false,
        ReturnPathBlocked: false,
        MtuHint: false,
        LevelShiftEvaluated: false,
        LevelShift: null,
        TestTimes.Start,
        TimeSpan.FromMinutes(1));

    public static LossSummary Loss(long sent, long lost, double gapMs) =>
        new(sent, sent - lost, lost, 0, 0, 0, 0, 0, lost > 0 ? 1 : 0, (int)lost, gapMs, null, null, []);

    /// <summary>One second of echo starting <paramref name="second"/> s after the run start.</summary>
    public static SecondInterval Second(int second, double p50, double min, double max, int lost = 0, TestDirection? underLoad = null) =>
        new(second, TestTimes.Start.AddSeconds(second), 50, 50 - lost, lost, min, p50, max, 0.9, 1.2, underLoad);

    public static ThroughputInterval Throughput(TestDirection direction, int second, long bytes, bool omit = false) =>
        new(direction, second, bytes, omit, [bytes / 4, bytes / 4, bytes / 4, bytes / 4]);

    /// <summary>The mockup's HQ sample (18 % · 31 %, 6 %, Ethernet 1 Gbit/s · 12 / 401 Mbit/s, 3 Mbit/s, 0 · 0, 0 · 0.01 %, wired).</summary>
    public static HostMetricsSample HostSample(long utcTicks, double busiestCorePct = 31, long errors = 0) => new(
        utcTicks, 18, busiestCorePct, 6, "Ethernet", 1_000_000_000, true, 12_000_000, 401_000_000, 3_000_000, errors, 0, 0, 0.01,
        ConnectionKind.Wired, null, false, "Synced ±0.8 ms");

    /// <summary>The run a snapshot came from, for <c>InMemoryRunStore</c> (Your notes).</summary>
    public static Run StoredRun(RunSnapshot snapshot, LinkSettings link) => new()
    {
        Id = snapshot.Id,
        PeerId = snapshot.PeerId,
        Profile = snapshot.Profile,
        Plan = ProfilePlanner.Plan(snapshot.Request, Local, Peer, link),
        Granted = [],
        ProtocolVersion = 1,
        StartedUtc = snapshot.StartedUtc,
        EndedUtc = snapshot.StartedUtc + snapshot.Elapsed,
        StartedBy = StartedBy,
        Outcome = snapshot.Outcome,
        Phases = snapshot.Phases,
        IsInitiator = true,
    };

    private static RunSnapshot Base(DeviceId peer, ProfileKind profile) => new(
        RunId.New(),
        profile,
        "HQ ↔ Branch-02",
        "latency 1 min · 400 Mbit/s (50 %) · 10 s each way · started by a.lee on HQ",
        RunOutcome.Running,
        TestTimes.Start,
        peer,
        Peer,
        Local,
        null,
        null,
        new RunRequest(peer, profile, TimeSpan.FromMinutes(1), 400, TimeSpan.FromSeconds(10), StartedBy),
        TimeSpan.FromSeconds(9),
        TimeSpan.FromSeconds(24),
        0.38,
        [Phase(PhaseKind.Connecting, "Connecting", PhaseState.Done, "0.2 s"), Phase(PhaseKind.Saving, "Saving", PhaseState.Waiting, string.Empty)],
        [],
        CoverageLine.NotTested(profile),
        [],
        [],
        [],
        [HostSample(TestTimes.Start.UtcTicks), HostSample(TestTimes.Start.AddSeconds(1).UtcTicks)],
        [HostSample(TestTimes.Start.UtcTicks) with { CpuTotalPct = 22, BusiestCorePct = 44, ClockText = "Synced ±1.1 ms" }],
        RunSummary.Empty,
        IsLive: true);

    private static PhaseProgress Phase(PhaseKind kind, string name, PhaseState state, string value) => new(kind, name, state, value);

    private static List<SecondInterval> IdleSeconds()
    {
        double[] idle = [12.3, 12.5, 12.4, 12.6, 12.2, 12.4, 13.1, 12.5, 12.4, 12.3, 12.6, 12.8, 12.5, 12.4, 12.3, 12.5];
        return [.. idle.Select((p50, i) => Second(i, p50, p50 - 0.4, p50 + 1.0, lost: i == 5 ? 1 : 0))];
    }

    private static List<SecondInterval> LoadedSeconds(int count)
    {
        double[] loaded = [17.8, 18.6, 19.2, 18.4, 18.9, 18.1, 18.7, 19.4, 18.2, 18.8, 18.5, 18.3, 18.9, 19.1, 18.6, 18.4];
        return [.. loaded.Take(count).Select((p50, i) => Second(30 + i, p50, p50 - 1, p50 + 2, underLoad: TestDirection.InitiatorToResponder))];
    }

    private static IEnumerable<ThroughputInterval> Forward(int seconds) =>
        Enumerable.Range(0, seconds).Select(s => Throughput(TestDirection.InitiatorToResponder, s, s < 2 ? 25_000_000 : 50_000_000, omit: s < 2));

    private static IEnumerable<ThroughputInterval> Reverse(int seconds) =>
        Enumerable.Range(0, seconds).Select(s => Throughput(TestDirection.ResponderToInitiator, s, s < 2 ? 24_000_000 : 49_750_000, omit: s < 2));

    private static DirectionThroughput Direction(TestDirection direction, double goodput, double[] streams) => new(
        direction, goodput, goodput - 2, goodput + 1, streams,
        [.. streams.Select((_, i) => new StreamTcpStats(i, 18_400, 1_250, 12_500_000, 2_000_000, "cubic"))],
        0.01, 18.4, "cubic", 50, 1.02, 400, true, false, false);
}

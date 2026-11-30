using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NetworkTester.Domain.Activity;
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
using NetworkTester.Domain.Verdicts;
using NetworkTester.Engine.Export;
using NetworkTester.Engine.Monitoring;
using NetworkTester.Engine.Persistence;
using NetworkTester.Engine.Runs;
using NetworkTester.Engine.Tests.Support.Fakes;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Export;

/// <summary>
/// Fixed runs, chunks, rollups and Activity rows for the CSV and Copy summary goldens (placeholder names HQ, Branch-02,
/// a.lee; times on 28 Nov 2026, the mockup's 09:12 at UTC+08:00). Ids are fixed so a golden is byte-for-byte stable.
/// </summary>
internal sealed class ExportTestData : IDisposable
{
    public static readonly DeviceId PeerId = new(Guid.Parse("3f2b8c1e-5d4a-4e7f-9a1b-2c3d4e5f6a7b"));
    public static readonly DeviceId LocalId = new(Guid.Parse("11111111-2222-4333-8444-555555555555"));
    public static readonly RunId QuickCheckId = new(Guid.Parse("aaaaaaaa-bbbb-4ccc-8ddd-eeeeeeeeeeee"));
    public static readonly RunId CommissionId = new(Guid.Parse("bbbbbbbb-cccc-4ddd-8eee-ffffffffffff"));
    public static readonly DateTimeOffset Started = new(2026, 11, 28, 1, 12, 3, TimeSpan.Zero);
    public static readonly TimeZoneInfo Plus8 = TimeZoneInfo.CreateCustomTimeZone("site+8", TimeSpan.FromHours(8), "site+8", "site+8");

    public ExportTestData()
    {
        Time = new FakeTimeProvider(Started.AddMinutes(30));
        Time.SetLocalTimeZone(Plus8);
        Devices.SaveLocalAsync(new LocalDevice(LocalId, "HQ", "hq.example.lan", "10.20.0.5", null, 47200, 47201), CancellationToken.None).GetAwaiter().GetResult();
        Devices.UpsertPeerAsync(Peer("Branch-02") with { UtcOffsetMinutes = 480 }, CancellationToken.None).GetAwaiter().GetResult();
        Exporter = new CsvRunExporter(Runs, Rollups, Gaps, Notes, Activity, Devices, Time, NullLogger<CsvRunExporter>.Instance);
        Summary = new SummaryTextBuilder(Runs, Devices, Time);
    }

    public FakeTimeProvider Time { get; }

    public FakeDeviceStore Devices { get; } = new();

    public InMemoryRunStore Runs { get; } = new();

    public InMemoryRollupStore Rollups { get; } = new();

    public InMemoryGapStore Gaps { get; } = new();

    public InMemoryTimelineNoteStore Notes { get; } = new();

    public FakeActivityLog Activity { get; } = new();

    public CsvRunExporter Exporter { get; }

    public SummaryTextBuilder Summary { get; }

    public SandboxFolder Folder { get; } = new();

    public string ExportFolder => Folder.AppDirectory;

    public static PeerDevice Peer(string name) => new(
        PeerId, name, "branch02.example.lan", "10.20.0.6", null, Fingerprint.FromHex(new string('A', 64)), "1.0.0", 1, Started.AddDays(-3),
        "a.lee", DialDirections.Both, false, null, null, null);

    /// <summary>A Quick check with six echoes (warm-up, received, lost, late), connect attempts and both devices' host seconds.</summary>
    public async Task<Run> AddQuickCheckAsync(bool rawChunks = true)
    {
        var echo = UdpEchoSpec.Default(TimeSpan.FromSeconds(30));
        var run = BaseRun(QuickCheckId, ProfileKind.QuickCheck, [echo, TcpConnectSpec.Default(TimeSpan.FromSeconds(1))]) with
        {
            EndedUtc = Started.AddSeconds(30),
            Summary = new RunSummary { Latency = Latency(12.4, 11.9, PercentileValue.TooFew, PercentileValue.TooFew, 300, 0) },
        };
        await Runs.CreateAsync(run, CancellationToken.None);
        await Runs.SaveAsync(run, CancellationToken.None);
        const long t0 = 5_000_000_000;
        EchoSample[] echoes =
        [
            new(0, SizeClass.Small, 72, t0, t0 + 12_500_000, 20_000, t0 + 6_000_000, EchoStatus.Received, true, null),
            new(1, SizeClass.Small, 72, t0 + 100_000_000, t0 + 112_400_000, 20_000, null, EchoStatus.Received, false, null),
            new(2, SizeClass.Large, 1_300, t0 + 200_000_000, t0 + 213_100_000, 25_000, null, EchoStatus.Received, false, null),
            new(3, SizeClass.Small, 72, t0 + 300_000_000, null, null, null, EchoStatus.Lost, false, null),
            new(4, SizeClass.Small, 72, t0 + 400_000_000, t0 + 1_650_000_000, 20_000, null, EchoStatus.Late, false, TestDirection.InitiatorToResponder),
            new(5, SizeClass.Small, 72, t0 + 500_000_000, null, null, null, EchoStatus.InFlightAtStop, false, null),
        ];
        if (rawChunks)
        {
            await Runs.AppendChunkAsync(new SampleChunk(run.Id, SampleChunkKind.Echo, 0, Started, Started.AddSeconds(30), echoes.Length,
                SampleChunkCodec.EncodeEcho(echoes)), CancellationToken.None);
            ConnectAttempt[] attempts = [new(1, 11_200_000, ConnectOutcome.Connected, false), new(2, null, ConnectOutcome.TimedOut, true)];
            await Runs.AppendChunkAsync(new SampleChunk(run.Id, SampleChunkKind.Connect, 0, Started.AddSeconds(28), Started.AddSeconds(30), 2,
                SampleChunkCodec.EncodeConnect(attempts)), CancellationToken.None);
        }

        SecondInterval[] seconds =
        [
            new(0, Started, 10, 10, 0, 11.9, 12.4, 13.2, 0.4, 0.9, null),
            new(1, Started.AddSeconds(1), 10, 9, 1, 12.0, 12.6, 14.1, 0.5, 1.1, TestDirection.InitiatorToResponder),
        ];
        await Runs.AppendChunkAsync(new SampleChunk(run.Id, SampleChunkKind.Intervals1s, 0, Started, Started.AddSeconds(1), 2,
            SampleChunkCodec.EncodeIntervals(seconds, [])), CancellationToken.None);
        await Runs.AppendChunkAsync(new SampleChunk(run.Id, SampleChunkKind.HostMetricsLocal, 0, Started, Started, 1,
            SampleChunkCodec.EncodeHostMetrics([Host(Started, "Ethernet")], SampleChunkKind.HostMetricsLocal)), CancellationToken.None);
        await Runs.AppendChunkAsync(new SampleChunk(run.Id, SampleChunkKind.HostMetricsPeer, 0, Started, Started, 1,
            SampleChunkCodec.EncodeHostMetrics([Host(Started, "Wi-Fi, \"office\"") with { Connection = ConnectionKind.WiFi, WifiSignalPct = 72 }],
                SampleChunkKind.HostMetricsPeer)), CancellationToken.None);
        return run;
    }

    /// <summary>A Throughput run with one second per direction (2 streams) and host seconds of both devices.</summary>
    public async Task<Run> AddThroughputAsync()
    {
        var spec = new TcpThroughputSpec(TestDirection.InitiatorToResponder, 400, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(1), 2, 128 * 1024, null);
        var run = BaseRun(CommissionId, ProfileKind.Throughput, [spec]);
        await Runs.CreateAsync(run, CancellationToken.None);
        ThroughputInterval[] intervals =
        [
            new(TestDirection.InitiatorToResponder, 1, 60_250_000, false, [30_000_000, 30_250_000]),
            new(TestDirection.ResponderToInitiator, 12, 58_875_000, false, [29_000_000, 29_875_000]),
        ];
        await Runs.AppendChunkAsync(new SampleChunk(run.Id, SampleChunkKind.ThroughputIntervals, 0, Started.AddSeconds(1), Started.AddSeconds(12), 2,
            SampleChunkCodec.EncodeThroughput(intervals)), CancellationToken.None);
        await Runs.AppendChunkAsync(new SampleChunk(run.Id, SampleChunkKind.HostMetricsLocal, 0, Started, Started, 1,
            SampleChunkCodec.EncodeHostMetrics([Host(Started, "Ethernet")], SampleChunkKind.HostMetricsLocal)), CancellationToken.None);
        await Runs.AppendChunkAsync(new SampleChunk(run.Id, SampleChunkKind.HostMetricsPeer, 0, Started, Started, 1,
            SampleChunkCodec.EncodeHostMetrics([Host(Started, "Ethernet 2")], SampleChunkKind.HostMetricsPeer)), CancellationToken.None);
        return run;
    }

    /// <summary>The Copy summary golden's Commission link (FEATURES 2.9 layout, the mockup's numbers).</summary>
    public static Run Commission()
    {
        var echo = UdpEchoSpec.Default(TimeSpan.FromMinutes(1));
        var throughput = new TcpThroughputSpec(TestDirection.InitiatorToResponder, 400, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(2), 4, 128 * 1024, null);
        return BaseRun(CommissionId, ProfileKind.CommissionLink, [echo, throughput, echo with { MeasureUnderLoad = true, LargeEvery = 0 }]) with
        {
            EndedUtc = new DateTimeOffset(2026, 11, 28, 1, 14, 41, TimeSpan.Zero),
            Summary = new RunSummary
            {
                Latency = Latency(12.4, 11.9, PercentileValue.Of(14.1), PercentileValue.Of(18.9), 2_900, 0),
                Throughput = new ThroughputSummary(Direction(TestDirection.InitiatorToResponder, 482), Direction(TestDirection.ResponderToInitiator, 471)),
                UnderLoad = new LoadedLatencySummary(12.4, PercentileValue.Of(14.1), 18.4, PercentileValue.Of(20.1), 6.0, BufferbloatGrade.Good, null,
                    16.4, PercentileValue.Of(18.0), 4.0, BufferbloatGrade.Good, null, 12.5, 0),
            },
            Findings =
            [
                new Finding(FindingCode.CallsVerdict, Level.Green, "Good for calls: 12.4 ms median, no loss."),
                new Finding(FindingCode.CallsVerdict, Level.Green, "Throughput reached the chosen rate in both directions."),
            ],
            ThresholdsUsed = CallsThresholds.Provisional,
        };
    }

    /// <summary>The range summary golden's hour: the mockup's KPI values and one "app closed at DR-Site" gap.</summary>
    public static LinkHistory RangeHistory() => new(PeerId, Started, Started.AddHours(1), TimeSpan.FromMinutes(1), [],
        [new Gap(1, PeerId, GapKind.AppClosed, Started.AddMinutes(28), Started.AddMinutes(53), "DR-Site")],
        new LinkHistory.Totals(11.9, PercentileValue.Of(12.4), PercentileValue.Of(14.1), PercentileValue.Of(18.9), PercentileValue.Of(7.0),
            36_000, 0, 0, 0, 0.9, null, null, null, null),
        "Measured from HQ · 10 pps · 72 B", IsMeasuredHere: true);

    public static RunListItem[] RangeRuns() =>
    [
        new(CommissionId, Started.AddMinutes(20), ProfileKind.CommissionLink, "Commission link", "—", "All green",
            Level.Green, "a.lee (reported by HQ)", "Completed", Level.Green),
    ];

    public static LatencySummary Latency(double p50, double min, PercentileValue p95, PercentileValue p99, int sent, int lost)
    {
        var small = new RttStats(min, p50, p50, p95, p99, 20.0, p99.Value is { } high ? PercentileValue.Of(high - min) : PercentileValue.TooFew,
            sent - lost, p50);
        var loss = new LossSummary(sent, sent - lost, lost, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, []);
        return new LatencySummary(small, null, loss, null, new JitterSummary(0.9, 2.4, 0.9, PercentileValue.TooFew, PercentileValue.TooFew, sent - 1),
            null, [], 5, 0, 0, 0, null, false, false, false, false, null, Started, TimeSpan.FromSeconds(30));
    }

    public static ActivityEntry ActivityRow(long id, DateTimeOffset utc, ActivityKind kind, string eventText, string devices, string startedBy,
        string granted, long? volume, string outcome, OutcomeTone tone, RunId? runId = null) =>
        new(id, utc, kind, eventText, devices, startedBy, granted, volume, outcome, tone, runId, kind == ActivityKind.RefusedConnections ? null : PeerId);

    public static MinuteRollup Minute(DateTimeOffset minuteUtc, int sent, int received, params long[] rttUs)
    {
        var histogram = new LogHistogram();
        foreach (var us in rttUs)
        {
            histogram.Record(us);
        }

        return new MinuteRollup(PeerId, minuteUtc, sent, received, 0, sent - received, rttUs.Min(), histogram.ToBytes(), 900, 0, false, null, false);
    }

    public void Dispose() => Folder.Dispose();

    private static DirectionThroughput Direction(TestDirection direction, double mbps) =>
        new(direction, mbps, null, null, [], [], null, null, null, null, null, 400, true, false, false);

    private static HostMetricsSample Host(DateTimeOffset utc, string nic) => new(
        utc.UtcTicks, 18.5, 31.25, 6, nic, 1_000_000_000, true, 12_000_000, 401_000_000, 3_000_000, 0, 0, 0, 0.01,
        ConnectionKind.Wired, null, false, "Synced ±0.8 ms");

    private static Run BaseRun(RunId id, ProfileKind profile, IReadOnlyList<TestSpec> granted) => new()
    {
        Id = id,
        PeerId = PeerId,
        Profile = profile,
        Plan = new RunPlan(profile, [], TimeSpan.FromSeconds(30), TotalIsApproximate: false, IsHeavy: false),
        Granted = granted,
        ProtocolVersion = 1,
        StartedUtc = Started,
        EndedUtc = Started.AddSeconds(30),
        StartedBy = new ReportedUser("a.lee", "HQ"),
        Outcome = RunOutcome.Completed,
        Phases = [],
        IsInitiator = true,
    };
}

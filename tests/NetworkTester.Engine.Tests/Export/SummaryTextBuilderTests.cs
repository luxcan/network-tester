using NetworkTester.Domain.Badges;
using NetworkTester.Domain.Findings;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Statistics;
using NetworkTester.Engine.Export;
using NetworkTester.Engine.Monitoring;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Export;

/// <summary>Copy summary (FEATURES 2.9, PRP 19 § 5 "Copy summary"): goldens and the stored-not-recomputed rules.</summary>
public sealed class SummaryTextBuilderTests : IDisposable
{
    internal const string CommissionGolden = "Golden/Export/CommissionSummary.txt";
    internal const string RangeGolden = "Golden/Export/RangeSummary.txt";

    private static readonly SummarySites s_sites = new("HQ", TimeSpan.FromHours(8), "Branch-02", TimeSpan.FromHours(8), "HQ");

    private readonly ExportTestData _data = new();

    [Fact]
    public void SummaryTextBuilder_CommissionLink_MatchesGoldenText()
    {
        var text = SummaryTextBuilder.ForRun(ExportTestData.Commission(), s_sites);

        Golden.AssertMatchesText(CommissionGolden, text);
    }

    [Fact]
    public async Task SummaryTextBuilder_ForRunAsync_ReadsStoredRunAndBothOffsets()
    {
        await _data.Runs.CreateAsync(ExportTestData.Commission(), CancellationToken.None);

        var text = await _data.Summary.ForRunAsync(ExportTestData.CommissionId, CancellationToken.None);

        text.Should().Be(SummaryTextBuilder.ForRun(ExportTestData.Commission(), s_sites));
    }

    [Fact]
    public void SummaryTextBuilder_StartedBy_SaysAsReportedBy()
    {
        var run = ExportTestData.Commission() with { StartedBy = new ReportedUser("r.singh", "Branch-02"), IsInitiator = false };

        var lines = Lines(SummaryTextBuilder.ForRun(run, s_sites with { MeasuredFrom = "Branch-02" }));

        lines[2].Should().Be("Started by r.singh, as reported by Branch-02 · measured from Branch-02");
        lines[0].Should().Be("Network Tester · Commission link · Branch-02 ↔ HQ");
        lines.Should().Contain("Throughput: Branch-02 → HQ 482 Mbit/s · HQ → Branch-02 471 Mbit/s");
    }

    [Fact]
    public void SummaryTextBuilder_TimeLine_UtcPlusEachSiteLocal()
    {
        var sites = s_sites with { PeerUtcOffset = TimeSpan.FromHours(1) };

        var lines = Lines(SummaryTextBuilder.ForRun(ExportTestData.Commission(), sites));

        lines[1].Should().Be("Time: 2026-11-28 01:12:03–01:14:41 UTC · HQ 09:12–09:14 (UTC+08:00) · Branch-02 02:12–02:14 (UTC+01:00)");
    }

    [Fact]
    public void SummaryTextBuilder_PeerOffsetUnknown_SaysLocalTimeUnknown()
    {
        var lines = Lines(SummaryTextBuilder.ForRun(ExportTestData.Commission(), s_sites with { PeerUtcOffset = null }));

        lines[1].Should().EndWith(" · Branch-02 local time unknown");
    }

    [Fact]
    public void SummaryTextBuilder_StoppedPartial_UsesStoredOutcomeAndFindings()
    {
        var run = ExportTestData.Commission() with
        {
            Outcome = RunOutcome.StoppedByUser("a.lee", TimeSpan.FromSeconds(14)),
            Findings = [new Finding(FindingCode.CallsVerdict, Level.Amber, "Stored finding, as written at test time.")],
            Badges = [new TrustBadge(BadgeKind.CpuBound, Level.Amber, "Sender CPU-bound (one core 97 %)", BadgeSide.Local)],
        };

        var lines = Lines(SummaryTextBuilder.ForRun(run, s_sites));

        lines.Should().Contain("Outcome: Stopped by a.lee at 0:14 · partial");
        lines.Should().Contain("- Stored finding, as written at test time.");
        lines.Should().Contain("Trust: Sender CPU-bound (one core 97 %)");
    }

    [Fact]
    public void SummaryTextBuilder_QuickCheck_OmitsThroughputAndUnderLoadLines()
    {
        var run = ExportTestData.Commission() with
        {
            Profile = ProfileKind.QuickCheck,
            Granted = [Domain.Specs.UdpEchoSpec.Default(TimeSpan.FromSeconds(30))],
            Summary = new RunSummary { Latency = ExportTestData.Latency(12.6, 12.0, PercentileValue.TooFew, PercentileValue.TooFew, 300, 0) },
        };

        var lines = Lines(SummaryTextBuilder.ForRun(run, s_sites));

        lines.Should().NotContain(l => l.StartsWith("Throughput:", StringComparison.Ordinal) || l.StartsWith("Under load:", StringComparison.Ordinal));
        lines.Should().Contain("Method: UDP echo 72 B and 1,300 B, best effort (DSCP 0, UDP 47201)");
        lines.Should().Contain("Latency (small probes): RTT p50 12.6 ms · min 12.0 · p95 — · p99 — ms");
        lines.Should().Contain("Not tested: load (run Commission link), QoS classes, other times of day (see monitoring).");
    }

    [Fact]
    public void SummaryTextBuilder_Range_ListsGapsAndRuns()
    {
        var history = ExportTestData.RangeHistory();
        var runs = ExportTestData.RangeRuns();

        var text = _data.Summary.ForRange(history, runs, s_sites, history.FromUtc, history.ToUtc);

        Golden.AssertMatchesText(RangeGolden, text);
        Lines(text).Should().Contain("Gaps: app closed at DR-Site 09:40–10:05 (HQ time)");
    }

    [Fact]
    public void SummaryTextBuilder_Range_NoGaps_SaysNone()
    {
        var start = ExportTestData.Started;
        var history = new LinkHistory(ExportTestData.PeerId, start, start.AddHours(1), TimeSpan.FromMinutes(1), [], [],
            new LinkHistory.Totals(null, PercentileValue.None, PercentileValue.None, PercentileValue.None, PercentileValue.None, 0, 0, null, null,
                null, null, null, null, null),
            "Measured from Branch-02 · 1 pps · 72 B", IsMeasuredHere: false);

        var lines = Lines(_data.Summary.ForRange(history, [], s_sites, history.FromUtc, history.ToUtc));

        lines.Should().Contain("Gaps: none").And.Contain("Runs in this range: 0").And.Contain("Measured from Branch-02 · 1 pps · 72 B");
        lines.Should().Contain("Loss: — (0 of 0)");
    }

    public void Dispose() => _data.Dispose();

    private static string[] Lines(string text) => text.Split("\r\n");
}

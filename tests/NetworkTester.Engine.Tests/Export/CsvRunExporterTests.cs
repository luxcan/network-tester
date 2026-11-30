using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using NetworkTester.Domain.Activity;
using NetworkTester.Engine.Export;
using NetworkTester.Engine.Persistence;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Export;

/// <summary>The three CSV kinds of docs/export-csv.md (PRP 19 § 5, G2, G3, G7, G10).</summary>
public sealed partial class CsvRunExporterTests : IDisposable
{
    internal const string QuickCheckGolden = "Golden/Export/QuickCheckRun.csv";
    internal const string ActivityGolden = "Golden/Export/Activity.csv";

    private readonly ExportTestData _data = new();

    [Fact]
    public async Task CsvRunExporter_QuickCheckRun_MatchesGoldenCsv()
    {
        await _data.AddQuickCheckAsync();

        var result = await _data.Exporter.ExportRunAsync(ExportTestData.QuickCheckId, _data.ExportFolder, CancellationToken.None);

        Golden.AssertMatches(QuickCheckGolden, File.ReadAllBytes(result.FilePath));
        result.Rows.Should().Be(10, "6 echoes, 2 connect attempts, a host second per device");
        result.Note.Should().BeNull();
        Path.GetFileName(result.FilePath).Should().Be("NetworkTester_HQ-Branch-02_QuickCheck_20261128-011203Z.csv");
    }

    [Fact]
    public async Task CsvRunExporter_ThroughputRun_HostRowsForBothDevicesLabelledByName()
    {
        await _data.AddThroughputAsync();

        var result = await _data.Exporter.ExportRunAsync(ExportTestData.CommissionId, _data.ExportFolder, CancellationToken.None);

        var rows = Rows(result.FilePath);
        rows.Where(r => r["record"] == "host").Select(r => r["device"]).Should().Equal("HQ", "Branch-02");
        var totals = rows.Where(r => r["record"] == "throughput" && r["stream"].Length == 0).ToList();
        totals.Select(r => (r["from_device"], r["to_device"])).Should().Equal(("HQ", "Branch-02"), ("Branch-02", "HQ"));
        totals[0]["goodput_mbps"].Should().Be("482.000");
        rows.Count(r => r["record"] == "throughput" && r["stream"].Length > 0).Should().Be(4, "two streams per second");
    }

    [Fact]
    public async Task CsvRunExporter_HeaderRows_EqualCsvColumnsAndDocs()
    {
        await _data.AddQuickCheckAsync();
        await _data.Rollups.AppendAsync(ExportTestData.Minute(ExportTestData.Started, 600, 600, 12_400), CancellationToken.None);

        var run = await _data.Exporter.ExportRunAsync(ExportTestData.QuickCheckId, _data.ExportFolder, CancellationToken.None);
        var range = await _data.Exporter.ExportRangeAsync(ExportTestData.PeerId, ExportTestData.Started, ExportTestData.Started.AddHours(1),
            _data.ExportFolder, CancellationToken.None);
        var activity = await _data.Exporter.ExportActivityAsync(Query(), _data.ExportFolder, CancellationToken.None);

        Header(run.FilePath).Should().Equal(CsvColumns.Run);
        Header(range.FilePath).Should().Equal(CsvColumns.Range);
        Header(activity.FilePath).Should().Equal(CsvColumns.Activity);
        var docs = File.ReadAllText(Path.Combine(RepositoryRootLocator.Path, "docs", "export-csv.md"));
        DocumentedColumns(docs, "## Run file").Should().Equal(CsvColumns.Run);
        DocumentedColumns(docs, "## Range file").Should().Equal(CsvColumns.Range);
        DocumentedColumns(docs, "## Activity file").Should().Equal(CsvColumns.Activity);
    }

    [Fact]
    public async Task CsvRunExporter_UnderDeDeCulture_UsesDotDecimals()
    {
        await _data.AddQuickCheckAsync();
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
        try
        {
            var result = await _data.Exporter.ExportRunAsync(ExportTestData.QuickCheckId, _data.ExportFolder, CancellationToken.None);

            Golden.AssertMatches(QuickCheckGolden, File.ReadAllBytes(result.FilePath));
            Rows(result.FilePath)[1]["rtt_ms"].Should().Be("12.380");
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public async Task CsvRunExporter_FieldWithCommaQuoteOrNewline_IsQuoted()
    {
        await _data.AddQuickCheckAsync();
        await _data.Notes.AddAsync(new TimelineNote(0, ExportTestData.PeerId, ExportTestData.Started, null, "Carrier said: \"line, fixed\"\nlater", "a.lee"),
            CancellationToken.None);

        var run = await _data.Exporter.ExportRunAsync(ExportTestData.QuickCheckId, _data.ExportFolder, CancellationToken.None);
        var range = await _data.Exporter.ExportRangeAsync(ExportTestData.PeerId, ExportTestData.Started, ExportTestData.Started.AddHours(1),
            _data.ExportFolder, CancellationToken.None);

        File.ReadAllText(run.FilePath).Should().Contain(",\"Wi-Fi, \"\"office\"\"\",");
        File.ReadAllText(range.FilePath).Should().Contain("\"Carrier said: \"\"line, fixed\"\"\nlater\"");
    }

    [Fact]
    public async Task CsvRunExporter_NoArrowsInOutput()
    {
        await _data.AddThroughputAsync();
        await _data.Activity.AppendAsync(ExportTestData.ActivityRow(0, ExportTestData.Started, ActivityKind.LimitsChanged, "Limits changed", "HQ ↔ Branch-02",
            "a.lee", "Heavy tests per hour 4 → 6", null, "Saved", OutcomeTone.Normal), CancellationToken.None);

        var files = new[]
        {
            await _data.Exporter.ExportRunAsync(ExportTestData.CommissionId, _data.ExportFolder, CancellationToken.None),
            await _data.Exporter.ExportActivityAsync(Query(), _data.ExportFolder, CancellationToken.None),
        };

        foreach (var file in files)
        {
            var text = File.ReadAllText(file.FilePath, Encoding.UTF8);
            text.Should().NotContain("→").And.NotContain("↔");
        }

        File.ReadAllText(files[1].FilePath).Should().Contain("HQ and Branch-02").And.Contain("Heavy tests per hour 4 to 6");
    }

    [Fact]
    public async Task CsvRunExporter_ExistingFile_NeverOverwritten()
    {
        await _data.AddQuickCheckAsync();
        var first = await _data.Exporter.ExportRunAsync(ExportTestData.QuickCheckId, _data.ExportFolder, CancellationToken.None);
        var before = File.ReadAllBytes(first.FilePath);

        var second = await _data.Exporter.ExportRunAsync(ExportTestData.QuickCheckId, _data.ExportFolder, CancellationToken.None);

        Path.GetFileName(second.FilePath).Should().Be("NetworkTester_HQ-Branch-02_QuickCheck_20261128-011203Z (2).csv");
        File.ReadAllBytes(first.FilePath).Should().Equal(before);
    }

    [Fact]
    public async Task CsvRunExporter_DeviceNameWithInvalidChars_Sanitised()
    {
        await _data.Devices.UpsertPeerAsync(ExportTestData.Peer("Branch/02: \"east\""), CancellationToken.None);
        await _data.AddQuickCheckAsync();

        var result = await _data.Exporter.ExportRunAsync(ExportTestData.QuickCheckId, _data.ExportFolder, CancellationToken.None);

        Path.GetFileName(result.FilePath).Should().Be("NetworkTester_HQ-Branch-02- -east-_QuickCheck_20261128-011203Z.csv");
        Path.GetDirectoryName(result.FilePath).Should().Be(_data.ExportFolder, "the file goes only where the user chose (G9)");
    }

    [Fact]
    public async Task CsvRunExporter_RawChunksExpired_FallsBackToSecondsWithNote()
    {
        await _data.AddQuickCheckAsync(rawChunks: false);

        var result = await _data.Exporter.ExportRunAsync(ExportTestData.QuickCheckId, _data.ExportFolder, CancellationToken.None);

        result.Note.Should().Be("Raw samples older than 30 days were removed; exported per-second records instead.");
        var seconds = Rows(result.FilePath).Where(r => r["record"] == "echo_second").ToList();
        seconds.Should().HaveCount(2);
        seconds[1]["lost"].Should().Be("1");
        seconds[1]["rtt_p50_ms"].Should().Be("12.600");
        seconds[1]["under_load"].Should().Be("1");
    }

    [Fact]
    public async Task CsvRunExporter_RangeExport_MinuteRowsGapsAndNotes()
    {
        var start = ExportTestData.Started;
        await _data.Rollups.AppendAsync(ExportTestData.Minute(start, 600, 600, 12_400, 12_600), CancellationToken.None);
        await _data.Rollups.AppendAsync(ExportTestData.Minute(start.AddMinutes(2), 600, 598, 12_500), CancellationToken.None);
        await _data.Gaps.OpenAsync(new Gap(0, ExportTestData.PeerId, GapKind.AppClosed, start.AddMinutes(1), start.AddMinutes(2), "DR-Site"), CancellationToken.None);
        await _data.Notes.AddAsync(new TimelineNote(0, ExportTestData.PeerId, start.AddSeconds(90), null, "Carrier maintenance", "a.lee"), CancellationToken.None);

        var result = await _data.Exporter.ExportRangeAsync(ExportTestData.PeerId, start, start.AddHours(1), _data.ExportFolder, CancellationToken.None);

        var rows = Rows(result.FilePath);
        rows.Select(r => r["record"]).Should().Equal("minute", "gap", "note", "minute");
        rows[0]["from_device"].Should().Be("HQ", "HQ's id is lower: it is the designated initiator");
        rows[0]["rtt_p95_ms"].Should().BeEmpty("two probes are too few for p95 (M-3)");
        rows[1]["label"].Should().Be("app closed at DR-Site");
        rows[1]["gap_kind"].Should().Be("app_closed");
        rows[2]["note"].Should().Be("Carrier maintenance");
        rows[3]["lost_reverse"].Should().Be("2");
        Path.GetFileName(result.FilePath).Should().Be("NetworkTester_HQ-Branch-02_range_20261128-011203Z_20261128-021203Z.csv");
    }

    [Fact]
    public async Task CsvRunExporter_ActivityExport_MatchesGoldenCsv()
    {
        await AddActivityRowsAsync(_data);

        var result = await _data.Exporter.ExportActivityAsync(Query(), _data.ExportFolder, CancellationToken.None);

        Golden.AssertMatches(ActivityGolden, File.ReadAllBytes(result.FilePath));
        result.Rows.Should().Be(3);
        Path.GetFileName(result.FilePath).Should().Be("NetworkTester_HQ_activity_20261128-014203Z.csv");
    }

    [Fact]
    public async Task CsvRunExporter_MissingFolder_ThrowsIoException()
    {
        await _data.AddQuickCheckAsync();

        var export = () => _data.Exporter.ExportRunAsync(ExportTestData.QuickCheckId, Path.Combine(_data.ExportFolder, "gone"), CancellationToken.None);

        await export.Should().ThrowAsync<DirectoryNotFoundException>();
    }

    public void Dispose() => _data.Dispose();

    internal static async Task AddActivityRowsAsync(ExportTestData data)
    {
        var start = ExportTestData.Started;
        await data.Activity.AppendAsync(ExportTestData.ActivityRow(0, start, ActivityKind.Test, "Commission link", "HQ ↔ Branch-02", "a.lee on HQ",
            "400 Mbit/s · 10 s each way · 4 streams", 1_000_000_000, "Completed", OutcomeTone.Normal, ExportTestData.CommissionId), CancellationToken.None);
        await data.Activity.AppendAsync(ExportTestData.ActivityRow(0, start.AddMinutes(5), ActivityKind.RefusedConnections, "Refused connections",
            "from 203.0.113.7", "not a paired device", string.Empty, null, "14 refused in 5 min, dropped silently", OutcomeTone.Error), CancellationToken.None);
        await data.Activity.AppendAsync(ExportTestData.ActivityRow(0, start.AddMinutes(9), ActivityKind.AppClosed, "App closed", "DR-Site", string.Empty,
            string.Empty, null, "Not running (app closed)", OutcomeTone.Muted), CancellationToken.None);
    }

    private static ActivityQuery Query() =>
        new(null, null, ExportTestData.Started.AddDays(-7), ExportTestData.Started.AddDays(1), 2_000);

    private static string[] Header(string path) => File.ReadLines(path).First().Split(',');

    /// <summary>The data rows as column → value (the test data never quotes a field these tests read).</summary>
    private static List<Dictionary<string, string>> Rows(string path)
    {
        var lines = File.ReadAllLines(path);
        var header = lines[0].Split(',');
        return [.. lines.Skip(1).Where(l => !l.Contains('"', StringComparison.Ordinal))
            .Select(l => header.Zip(l.Split(',')).ToDictionary(p => p.First, p => p.Second))];
    }

    private static List<string> DocumentedColumns(string docs, string heading)
    {
        var start = docs.IndexOf(heading, StringComparison.Ordinal);
        start.Should().BeGreaterThanOrEqualTo(0, heading + " is in docs/export-csv.md");
        var end = docs.IndexOf("\n## ", start + heading.Length, StringComparison.Ordinal);
        var section = end < 0 ? docs[start..] : docs[start..end];
        return [.. DocumentedColumn().Matches(section).Select(m => m.Groups[1].Value)];
    }

    [GeneratedRegex(@"^\| `([a-z0-9_]+)` \|", RegexOptions.Multiline)]
    private static partial Regex DocumentedColumn();
}

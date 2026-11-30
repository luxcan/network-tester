using NetworkTester.Engine.Export;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Export;

/// <summary>
/// The ONLY writer of <c>Golden/Export/</c> (PRP 22 T-8): a changed golden is a changed CSV or summary format, which the
/// append-only column rule (docs/export-csv.md) must allow. Un-skip locally, run once, review every file, skip again.
/// </summary>
public sealed class ExportGoldenRegenerator
{
    private const string SourceFolder = "tests/NetworkTester.Engine.Tests/";

    [Fact(Skip = "Opt-in: un-skip locally to rewrite goldens")]
    public async Task Golden_Regenerate_Export()
    {
        using (var data = new ExportTestData())
        {
            await data.AddQuickCheckAsync();
            var run = await data.Exporter.ExportRunAsync(ExportTestData.QuickCheckId, data.ExportFolder, CancellationToken.None);
            Golden.Write(SourceFolder + CsvRunExporterTests.QuickCheckGolden, File.ReadAllBytes(run.FilePath));
        }

        using (var data = new ExportTestData())
        {
            await CsvRunExporterTests.AddActivityRowsAsync(data);
            var activity = await data.Exporter.ExportActivityAsync(
                new(null, null, ExportTestData.Started.AddDays(-7), ExportTestData.Started.AddDays(1), 2_000), data.ExportFolder, CancellationToken.None);
            Golden.Write(SourceFolder + CsvRunExporterTests.ActivityGolden, File.ReadAllBytes(activity.FilePath));
        }

        var sites = new SummarySites("HQ", TimeSpan.FromHours(8), "Branch-02", TimeSpan.FromHours(8), "HQ");
        Golden.Write(SourceFolder + SummaryTextBuilderTests.CommissionGolden,
            System.Text.Encoding.UTF8.GetBytes(SummaryTextBuilder.ForRun(ExportTestData.Commission(), sites)));

        using (var data = new ExportTestData())
        {
            var history = ExportTestData.RangeHistory();
            var runs = ExportTestData.RangeRuns();
            Golden.Write(SourceFolder + SummaryTextBuilderTests.RangeGolden,
                System.Text.Encoding.UTF8.GetBytes(data.Summary.ForRange(history, runs, sites, history.FromUtc, history.ToUtc)));
        }
    }
}

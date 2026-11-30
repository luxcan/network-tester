using NetworkTester.Domain.Activity;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Runs;
using NetworkTester.Engine.Export;

namespace NetworkTester.App.Tests.Support;

/// <summary>Records every export (kind, folder) and answers with <see cref="Rows"/> rows, or throws <see cref="Failure"/>.</summary>
internal sealed class FakeRunExporter : IRunExporter
{
    private readonly Lock _lock = new();
    private readonly List<(string Kind, string Folder, object Subject)> _calls = [];

    public long Rows { get; set; } = 36_000;

    public string? Note { get; set; }

    public Exception? Failure { get; set; }

    public IReadOnlyList<(string Kind, string Folder, object Subject)> Calls
    {
        get
        {
            lock (_lock)
            {
                return [.. _calls];
            }
        }
    }

    public Task<ExportResult> ExportRunAsync(RunId runId, string folder, CancellationToken ct) => Record("run", folder, runId);

    public Task<ExportResult> ExportRangeAsync(DeviceId peerId, DateTimeOffset fromUtc, DateTimeOffset toUtc, string folder, CancellationToken ct) =>
        Record("range", folder, (peerId, fromUtc, toUtc));

    public Task<ExportResult> ExportActivityAsync(ActivityQuery query, string folder, CancellationToken ct) => Record("activity", folder, query);

    private Task<ExportResult> Record(string kind, string folder, object subject)
    {
        lock (_lock)
        {
            _calls.Add((kind, folder, subject));
        }

        return Failure is { } failure
            ? Task.FromException<ExportResult>(failure)
            : Task.FromResult(new ExportResult(Path.Combine(folder, kind + ".csv"), Rows, Note));
    }
}

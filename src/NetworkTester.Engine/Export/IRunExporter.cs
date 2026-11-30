using NetworkTester.Domain.Activity;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Runs;

namespace NetworkTester.Engine.Export;

/// <summary>
/// CSV export (FEATURES 2.9, docs/export-csv.md): a run, a link's monitoring range, or the Activity list, written as a new
/// file in <c>folder</c> — the folder the user chose, the one write outside the app folder (PRP 19 G9). An existing file is
/// never overwritten. <see cref="IOException"/> / <see cref="UnauthorizedAccessException"/> mean the folder cannot be written.
/// </summary>
public interface IRunExporter
{
    Task<ExportResult> ExportRunAsync(RunId runId, string folder, CancellationToken ct);

    Task<ExportResult> ExportRangeAsync(DeviceId peerId, DateTimeOffset fromUtc, DateTimeOffset toUtc, string folder, CancellationToken ct);

    Task<ExportResult> ExportActivityAsync(ActivityQuery query, string folder, CancellationToken ct);
}

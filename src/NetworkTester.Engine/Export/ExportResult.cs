namespace NetworkTester.Engine.Export;

/// <summary>
/// A written CSV file: where it went, how many data rows it holds (the header not counted) and an optional sentence for the
/// notice ("Raw samples older than 30 days were removed; exported per-second records instead.").
/// </summary>
public sealed record ExportResult(string FilePath, long Rows, string? Note);

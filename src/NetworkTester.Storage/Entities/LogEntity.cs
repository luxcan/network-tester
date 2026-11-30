namespace NetworkTester.Storage.Entities;

/// <summary>
/// A row of <c>Logs</c>. Written only by <c>LogWriterQueue</c> through its own connection (PRP 05 G8); the column
/// names here are the ones its prepared INSERT uses.
/// </summary>
public sealed class LogEntity
{
    public long Id { get; set; }

    public long UtcTicks { get; set; }

    public int Level { get; set; }

    public string Category { get; set; } = string.Empty;

    public int EventId { get; set; }

    public string Message { get; set; } = string.Empty;

    public string? Exception { get; set; }
}

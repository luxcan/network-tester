namespace NetworkTester.Storage.Logging;

/// <summary>One queued row of the <c>Logs</c> table.</summary>
internal readonly record struct LogRow(long UtcTicks, int Level, string Category, int EventId, string Message, string? Exception);

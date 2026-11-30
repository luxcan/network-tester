namespace NetworkTester.Engine.Persistence;

/// <summary>"Disk used — 312 MB of 5 GB budget" and the low-disk state (Settings, status strip).</summary>
public sealed record StorageUsage(
    long UsedBytes,
    long BudgetBytes,
    long FreeBytes,
    long FreeFloorBytes,
    bool IsLowDisk,
    string? PausedReason,
    DateTimeOffset MeasuredUtc);

namespace NetworkTester.Engine.Persistence;

public interface IStorageMaintenance
{
    /// <summary>Bytes used, budget, free space, low-disk flag.</summary>
    Task<StorageUsage> GetUsageAsync(CancellationToken ct);

    /// <summary>FEATURES 2.5 retention; called hourly by the Engine.</summary>
    Task RunRetentionAsync(CancellationToken ct);
}

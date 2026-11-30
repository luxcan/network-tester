using NetworkTester.Domain;
using NetworkTester.Engine.Persistence;

namespace NetworkTester.Engine.Tests.Support.Fakes;

/// <summary>An <see cref="IStorageMaintenance"/> that counts retention passes and can be told to fail.</summary>
internal sealed class InMemoryStorageMaintenance(TimeProvider time) : IStorageMaintenance
{
    private int _passes;

    public int RetentionPasses => Volatile.Read(ref _passes);

    public Exception? FailWith { get; set; }

    public Task<StorageUsage> GetUsageAsync(CancellationToken ct) => Task.FromResult(new StorageUsage(
        0, NetworkTesterDefaults.DiskBudgetBytes, long.MaxValue, NetworkTesterDefaults.FreeFloorBytes, false, null, time.GetUtcNow()));

    public Task RunRetentionAsync(CancellationToken ct)
    {
        Interlocked.Increment(ref _passes);
        return FailWith is { } failure ? Task.FromException(failure) : Task.CompletedTask;
    }
}

using System.Collections.Concurrent;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Runs;
using NetworkTester.Engine.Runs;

namespace NetworkTester.App.Tests.Support;

/// <summary>Stored runs by id (<see cref="Snapshots"/>) and the Runs-table rows per peer (<see cref="Listed"/>); records every load.</summary>
internal sealed class FakeRunQueries : IRunQueries
{
    public ConcurrentDictionary<RunId, RunSnapshot> Snapshots { get; } = new();

    public List<RunListItem> Listed { get; } = [];

    public ConcurrentQueue<RunId> Loads { get; } = new();

    public Task<RunSnapshot?> LoadSnapshotAsync(RunId id, CancellationToken ct)
    {
        Loads.Enqueue(id);
        return Task.FromResult(Snapshots.GetValueOrDefault(id));
    }

    public Task<IReadOnlyList<RunListItem>> ListForPeerAsync(DeviceId peerId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<RunListItem>>([.. Listed.Where(item => item.StartedUtc >= fromUtc && item.StartedUtc <= toUtc)]);
}

using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Runs;

namespace NetworkTester.Engine.Runs;

/// <summary>Stored runs, as the same <see cref="RunSnapshot"/> a live run shows.</summary>
public interface IRunQueries
{
    /// <summary>Null when there is no such run; <see cref="RunSnapshot.IsLive"/> is false.</summary>
    Task<RunSnapshot?> LoadSnapshotAsync(RunId id, CancellationToken ct);

    Task<IReadOnlyList<RunListItem>> ListForPeerAsync(DeviceId peerId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct);
}

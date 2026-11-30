using NetworkTester.Domain.Devices;

namespace NetworkTester.Engine.Persistence;

public interface IGapStore
{
    /// <summary>Stores a gap (usually still open) and returns its id.</summary>
    Task<long> OpenAsync(Gap gap, CancellationToken ct);

    Task CloseAsync(long gapId, DateTimeOffset endUtc, CancellationToken ct);

    /// <summary>
    /// Gaps overlapping [from, to), oldest first: for a peer, its own and the device-wide ones (PeerId null);
    /// for null, only the device-wide ones.
    /// </summary>
    Task<IReadOnlyList<Gap>> ListAsync(DeviceId? peerId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct);
}

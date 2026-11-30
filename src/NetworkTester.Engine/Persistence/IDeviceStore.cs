using NetworkTester.Domain.Devices;

namespace NetworkTester.Engine.Persistence;

public interface IDeviceStore
{
    Task<LocalDevice?> GetLocalAsync(CancellationToken ct);

    /// <summary>Stores this PC's row; there is only ever one.</summary>
    Task SaveLocalAsync(LocalDevice device, CancellationToken ct);

    Task<IReadOnlyList<PeerDevice>> ListPeersAsync(bool includeRevoked, CancellationToken ct);

    Task<PeerDevice?> FindPeerAsync(DeviceId id, CancellationToken ct);

    Task<PeerDevice?> FindPeerByFingerprintAsync(Fingerprint fingerprint, CancellationToken ct);

    Task UpsertPeerAsync(PeerDevice peer, CancellationToken ct);

    /// <summary>
    /// Undoes a pairing that stored a NEW peer but did not complete: removes its row and link settings. Never the
    /// local row; no-op when absent. Not a user action (revoke is).
    /// </summary>
    Task DeletePeerAsync(DeviceId peerId, CancellationToken ct);

    /// <summary>The stored settings, or <see cref="LinkSettings.DefaultFor"/> when there are none.</summary>
    Task<LinkSettings> GetLinkSettingsAsync(DeviceId peerId, CancellationToken ct);

    Task SaveLinkSettingsAsync(LinkSettings settings, CancellationToken ct);

    /// <summary>Removes the pin (certificate) and adds the fingerprint to the deny list.</summary>
    Task RevokeAsync(DeviceId peerId, DateTimeOffset whenUtc, CancellationToken ct);

    Task<bool> IsDeniedAsync(Fingerprint fingerprint, CancellationToken ct);
}

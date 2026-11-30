using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Persistence;

namespace NetworkTester.Engine.Pairing;

/// <summary>
/// A device id is self-declared (Hello, HelloAck, PairIdentity) and bound to nothing: pairing must never take over the
/// row and pin of a peer already paired with another certificate. Both sides check before anything is pinned.
/// </summary>
internal static class PairingPeerCheck
{
    /// <summary>The stored row with this id (null for a new peer), and whether it belongs to another certificate.</summary>
    public static async Task<(PeerDevice? Existing, bool ClaimsAnotherPeer)> FindAsync(
        IDeviceStore devices, DeviceId id, Fingerprint fingerprint, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(devices);
        var existing = await devices.FindPeerAsync(id, ct).ConfigureAwait(false);
        return (existing, existing is not null && existing.Fingerprint != fingerprint);
    }
}

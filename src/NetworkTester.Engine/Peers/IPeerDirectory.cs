using NetworkTester.Domain.Devices;

namespace NetworkTester.Engine.Peers;

/// <summary>The Devices table seam: paired peers with their status, their link settings, address edits and revoke.</summary>
public interface IPeerDirectory
{
    /// <summary>Non-revoked first (by name), then the revoked ones (greyed, with the date).</summary>
    IReadOnlyList<PeerView> Peers { get; }

    /// <summary>Raised on an engine thread.</summary>
    event EventHandler? Changed;

    Task SaveLinkSettingsAsync(LinkSettings settings, CancellationToken ct);

    Task UpdateAddressAsync(DeviceId peerId, string address, CancellationToken ct);

    /// <summary>Kills open connections and sessions at once, deny-lists the identity and writes the Revoked row.</summary>
    Task RevokeAsync(DeviceId peerId, string revokedBy, CancellationToken ct);
}

using NetworkTester.Domain;
using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Control;

namespace NetworkTester.Engine.Peers;

/// <summary>
/// Where to dial a paired peer: its advertised address ("host", "host:port", "[v6]:port"; the control port by default),
/// else the address it was last reached at, else its host name. The host is resolved again on every dial (FEATURES 2.1).
/// </summary>
internal static class PeerDialRequest
{
    public static DialRequest For(PeerDevice peer, LocalDevice local, string purpose)
    {
        ArgumentNullException.ThrowIfNull(peer);
        ArgumentNullException.ThrowIfNull(local);
        var address = PeerAddress.TryParse(peer.AdvertisedAddress, NetworkTesterDefaults.ControlPort, out var parsed) && parsed is not null
            ? parsed
            : new PeerAddress(peer.LastResolvedAddress ?? peer.Hostname, NetworkTesterDefaults.ControlPort);
        return new DialRequest(address.Host, address.Port, purpose, peer.Id, peer.Name, local.InterfaceAddress);
    }
}

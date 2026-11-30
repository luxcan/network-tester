using NetworkTester.Domain.Devices;

namespace NetworkTester.Engine.Pairing;

/// <summary>
/// Data only (contracts.md § 5.3): the stored peer (its <see cref="PeerDevice.DialDirections"/> say who can start
/// tests) and whether the link goes through NAT. The success panel's texts are PRP 16's.
/// </summary>
public sealed record PairedPeer(PeerDevice Peer, bool ViaNat);

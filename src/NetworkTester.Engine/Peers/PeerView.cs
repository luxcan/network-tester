using NetworkTester.Domain.Devices;

namespace NetworkTester.Engine.Peers;

/// <summary>One row of the Devices table.</summary>
public sealed record PeerView(PeerDevice Peer, LinkSettings Link, PeerStatus Status);

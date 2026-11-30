using NetworkTester.Domain.Devices;

namespace NetworkTester.Engine.Sessions;

/// <summary>A paired peer reached a data port ("Reachable: Yes · … at 09:31", PRP 20). <see cref="Transport"/>: "tcp-data" | "udp-data".</summary>
public sealed class InboundContactEventArgs(DeviceId peer, string peerName, string transport, int localPort, DateTimeOffset atUtc) : EventArgs
{
    public const string TcpData = "tcp-data";
    public const string UdpData = "udp-data";

    public DeviceId Peer { get; } = peer;

    public string PeerName { get; } = peerName;

    public string Transport { get; } = transport;

    public int LocalPort { get; } = localPort;

    public DateTimeOffset AtUtc { get; } = atUtc;
}

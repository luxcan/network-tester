using System.Net;
using NetworkTester.Engine.Sessions;
using NetworkTester.Protocol.Probes;

namespace NetworkTester.Engine.Runners.UdpEcho;

/// <summary>
/// One probe type's handler on the shared data port (Echo: <see cref="UdpEchoResponder"/>; Mtu: PRP 11). Invoked ON
/// the data port's receive thread, after every P-12.2 admission step passed for the probe's session: it must
/// not block and must not allocate per packet.
/// </summary>
internal interface IUdpProbeHandler
{
    ProbeType Type { get; }

    void OnProbe(Span<byte> datagram, in ProbeHeader header, ArmedSession session, SocketAddress from, long receiveNs);

    /// <summary>
    /// Called from the receive thread at least every 50 ms, received packet or not: the handler's clock for
    /// once-per-second progress and for its sessions' ends (no timer type on the measurement path).
    /// </summary>
    void OnTick(long nowNs);
}

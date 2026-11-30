using System.Net.Sockets;
using NetworkTester.Domain.Samples;

namespace NetworkTester.Engine.Platform;

/// <summary>
/// Sender-side TCP statistics of one connected stream (measurement.md M-13): <c>SIO_TCP_INFO</c> v1 and
/// <c>SIO_IDEAL_SEND_BACKLOG_QUERY</c> on Windows. Never throws for a socket the OS cannot describe (PRP 10 G10):
/// <see cref="TryRead"/> returns false and the run carries the "TCP stats unavailable" badge input instead.
/// </summary>
public interface ITcpInfoReader
{
    /// <summary>RTT, retransmitted bytes, bytes sent and cwnd; <c>Stream</c> is 0 and <c>CongestionControl</c> empty (the caller fills both).</summary>
    bool TryRead(Socket socket, out StreamTcpStats stats);

    /// <summary>The bytes the OS would like queued on this socket (it follows the BDP); null when it cannot say.</summary>
    int? IdealSendBacklog(Socket socket);
}

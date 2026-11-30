using System.Net;
using System.Net.Sockets;

namespace NetworkTester.Engine.Runners.TcpThroughput;

/// <summary>
/// The two things the initiator does to a stream socket before its hello (tests spy on the order, G1): the expert
/// window override (both buffers, BEFORE connect, because the window scale is negotiated in the SYN) and the connect.
/// </summary>
internal interface IStreamSocketSetup
{
    void SetBufferSizes(Socket socket, int bytes);

    ValueTask ConnectAsync(Socket socket, IPEndPoint peer, CancellationToken ct);
}

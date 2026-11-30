using System.Net;
using System.Net.Sockets;

namespace NetworkTester.Engine.Runners.TcpThroughput;

/// <summary>The real <see cref="IStreamSocketSetup"/>: SO_SNDBUF + SO_RCVBUF, then <see cref="Socket.ConnectAsync(EndPoint, CancellationToken)"/>.</summary>
internal sealed class SocketStreamSetup : IStreamSocketSetup
{
    public void SetBufferSizes(Socket socket, int bytes)
    {
        ArgumentNullException.ThrowIfNull(socket);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bytes);
        socket.SendBufferSize = bytes;
        socket.ReceiveBufferSize = bytes;
    }

    public ValueTask ConnectAsync(Socket socket, IPEndPoint peer, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(socket);
        return socket.ConnectAsync(peer, ct);
    }
}

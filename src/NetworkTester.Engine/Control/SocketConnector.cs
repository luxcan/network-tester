using System.Net;
using System.Net.Sockets;

namespace NetworkTester.Engine.Control;

/// <summary>A plain TCP connect, bound to this device's interface address when one is set.</summary>
internal sealed class SocketConnector : ISocketConnector
{
    public async Task<Socket> ConnectAsync(IPEndPoint remote, IPAddress? bindAddress, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(remote);
        var socket = new Socket(remote.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            if (bindAddress is not null)
            {
                socket.Bind(new IPEndPoint(bindAddress, 0));
            }

            await socket.ConnectAsync(remote, ct).ConfigureAwait(false);
            return socket;
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }
}

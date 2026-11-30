using System.Net;
using System.Net.Sockets;
using NetworkTester.Domain;
using NetworkTester.Engine.Platform;

namespace NetworkTester.Engine.Runners.UdpEcho;

/// <summary>
/// A UDP socket connected to the peer's data port (PRP 09 G3: the connected <c>Send</c>/<c>Receive</c> span overloads
/// allocate nothing), with DF set, the Winsock resets off and the 4 MB buffers of FEATURES 2.3.1.
/// </summary>
internal sealed class SocketDatagramChannel : IDatagramChannel
{
    private readonly Socket _socket;
    private readonly IUdpSocketOptions _options;

    public SocketDatagramChannel(IPEndPoint peer, IUdpSocketOptions options)
    {
        ArgumentNullException.ThrowIfNull(peer);
        ArgumentNullException.ThrowIfNull(options);
        _options = options;
        _socket = new Socket(peer.AddressFamily, SocketType.Dgram, ProtocolType.Udp)
        {
            ReceiveBufferSize = NetworkTesterDefaults.EchoReceiveBufferBytes,
            SendBufferSize = NetworkTesterDefaults.EchoReceiveBufferBytes,
        };
        try
        {
            _socket.Connect(peer);
            options.DisableConnReset(_socket);
            options.SetDontFragment(_socket, true);
        }
        catch
        {
            _socket.Dispose();
            throw;
        }
    }

    public AddressFamily Family => _socket.AddressFamily;

    /// <summary>For the DF read-back test.</summary>
    internal Socket Socket => _socket;

    public int Send(ReadOnlySpan<byte> datagram, out SocketError error) => _socket.Send(datagram, SocketFlags.None, out error);

    public int Receive(Span<byte> buffer, out SocketError error) => _socket.Receive(buffer, SocketFlags.None, out error);

    public bool WaitReadable(int microseconds)
    {
        try
        {
            return _socket.Poll(microseconds, SelectMode.SelectRead);
        }
        catch (ObjectDisposedException)
        {
            return false;
        }
    }

    public void SetDontFragment(bool enabled) => _options.SetDontFragment(_socket, enabled);

    public void Dispose() => _socket.Dispose();
}

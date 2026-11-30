using System.Net;
using System.Net.Sockets;
using NetworkTester.Platform.Windows.Network;

namespace NetworkTester.Engine.Tests.PlatformWindows.Network;

public sealed class WindowsUdpSocketOptionsTests
{
    private readonly WindowsUdpSocketOptions _options = new();

    [Fact]
    public void SetDontFragment_IPv4Socket_ReadsBackTrue()
    {
        using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);

        _options.SetDontFragment(socket, true);

        socket.DontFragment.Should().BeTrue();
    }

    [Fact]
    public void SetDontFragment_IPv6Socket_ReadsBackOne()
    {
        using var socket = new Socket(AddressFamily.InterNetworkV6, SocketType.Dgram, ProtocolType.Udp);

        _options.SetDontFragment(socket, true);

        socket.GetSocketOption(SocketOptionLevel.IPv6, (SocketOptionName)14).Should().Be(1, "IPV6_DONTFRAG");
    }

    [Fact]
    public void DisableConnReset_ClosedPeer_ReceiveDoesNotThrow()
    {
        using var closed = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        closed.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        var deadEnd = (IPEndPoint)closed.LocalEndPoint!;
        closed.Dispose();
        using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        socket.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        _options.DisableConnReset(socket);

        socket.SendTo(new byte[72], SocketFlags.None, deadEnd.Serialize());
        socket.Poll(200_000, SelectMode.SelectRead);
        var buffer = new byte[100];
        socket.Blocking = false;
        socket.Receive(buffer, SocketFlags.None, out var error);

        error.Should().NotBe(SocketError.ConnectionReset, "an ICMP port unreachable must not surface on the next receive (G6)");
    }

    [Fact]
    public void TryEnableReceiveTtlTos_MvpWithoutWsaRecvMsg_Declines()
    {
        using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);

        _options.TryEnableReceiveTtlTos(socket).Should().BeFalse("bytes 28/29 stay 0xFF until a WSARecvMsg receive path reads them");
    }
}

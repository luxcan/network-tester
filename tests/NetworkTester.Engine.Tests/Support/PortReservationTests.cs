using System.Net;
using System.Net.Sockets;
using NetworkTester.Engine.Tests.Support.Net;

namespace NetworkTester.Engine.Tests.Support;

public sealed class PortReservationTests
{
    [Fact]
    public void ReserveTcpAndUdp_PortIsFreeForBothUntilReleased()
    {
        using var reservation = PortReservation.ReserveTcpAndUdp();

        TryBind(SocketType.Dgram, ProtocolType.Udp, reservation.Port).Should().BeFalse("UDP is held");
        TryBind(SocketType.Stream, ProtocolType.Tcp, reservation.Port).Should().BeFalse("TCP is held");

        reservation.Release();

        TryBind(SocketType.Dgram, ProtocolType.Udp, reservation.Port).Should().BeTrue("UDP was released");
        TryBind(SocketType.Stream, ProtocolType.Tcp, reservation.Port).Should().BeTrue("TCP was released");
    }

    [Fact]
    public void ReserveTcp_PortIsHeldUntilReleased()
    {
        using var reservation = PortReservation.ReserveTcp();

        reservation.Port.Should().BePositive();
        TryBind(SocketType.Stream, ProtocolType.Tcp, reservation.Port).Should().BeFalse();

        reservation.Release();

        TryBind(SocketType.Stream, ProtocolType.Tcp, reservation.Port).Should().BeTrue();
    }

    private static bool TryBind(SocketType type, ProtocolType protocol, int port)
    {
        using var socket = new Socket(AddressFamily.InterNetwork, type, protocol);
        try
        {
            socket.Bind(new IPEndPoint(IPAddress.Loopback, port));
            return true;
        }
        catch (SocketException ex) when (ex.SocketErrorCode is SocketError.AddressAlreadyInUse or SocketError.AccessDenied)
        {
            return false;
        }
    }
}

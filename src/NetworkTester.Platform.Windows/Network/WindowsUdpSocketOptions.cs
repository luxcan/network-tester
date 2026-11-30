using System.Net.Sockets;
using NetworkTester.Engine.Platform;

namespace NetworkTester.Platform.Windows.Network;

/// <summary>
/// DF on both families (protocol.md P-8.3) and the two Winsock UDP resets off (PRP 09 G6). Receiving TTL/TOS needs a
/// <c>WSARecvMsg</c> receive path the data port does not have in the MVP, so <see cref="TryEnableReceiveTtlTos"/>
/// declines and the probe bytes 28/29 stay 0xFF (PRP 09 Deviations).
/// </summary>
internal sealed class WindowsUdpSocketOptions : IUdpSocketOptions
{
    private const SocketOptionName Ipv6DontFragment = (SocketOptionName)14;
    private const int SioUdpConnReset = unchecked((int)0x9800000C);
    private const int SioUdpNetReset = unchecked((int)0x9800000F);
    private static readonly byte[] s_off = [0, 0, 0, 0];

    public void SetDontFragment(Socket socket, bool enabled)
    {
        ArgumentNullException.ThrowIfNull(socket);
        switch (socket.AddressFamily)
        {
            case AddressFamily.InterNetwork:
                socket.DontFragment = enabled;
                break;
            case AddressFamily.InterNetworkV6:
                socket.SetSocketOption(SocketOptionLevel.IPv6, Ipv6DontFragment, enabled ? 1 : 0);
                break;
            default:
                throw new ArgumentException("Only IPv4 and IPv6 sockets carry DF.", nameof(socket));
        }
    }

    public void DisableConnReset(Socket socket)
    {
        ArgumentNullException.ThrowIfNull(socket);
        socket.IOControl(SioUdpConnReset, s_off, null);
        socket.IOControl(SioUdpNetReset, s_off, null);
    }

    public bool TryEnableReceiveTtlTos(Socket socket)
    {
        ArgumentNullException.ThrowIfNull(socket);
        return false;
    }
}

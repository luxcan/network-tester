using System.Net;
using System.Net.Sockets;

namespace NetworkTester.Engine.Runners.UdpEcho;

/// <summary>
/// Allocation-free reads of a <see cref="SocketAddress"/> (PRP 09 G4): its buffer is the raw <c>sockaddr</c> — family at
/// bytes 0–1, port big-endian at 2–3, IPv4 address at 4–7, IPv6 address at 8–23. Building an <c>IPEndPoint</c> from it
/// would allocate, so the receive path compares the bytes in place.
/// </summary>
internal static class SocketAddressBytes
{
    private const int PortOffset = 2;
    private const int IPv4Offset = 4;
    private const int IPv6Offset = 8;
    private const int IPv4Length = 4;
    private const int IPv6Length = 16;

    public static int Port(SocketAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);
        var buffer = address.Buffer.Span;
        return (buffer[PortOffset] << 8) | buffer[PortOffset + 1];
    }

    /// <summary>True when <paramref name="address"/> holds exactly <paramref name="ipBytes"/> (4 or 16 bytes) for its family.</summary>
    public static bool SameAddress(SocketAddress address, ReadOnlySpan<byte> ipBytes)
    {
        ArgumentNullException.ThrowIfNull(address);
        var buffer = address.Buffer.Span;
        return address.Family switch
        {
            AddressFamily.InterNetwork => ipBytes.Length == IPv4Length && buffer.Slice(IPv4Offset, IPv4Length).SequenceEqual(ipBytes),
            AddressFamily.InterNetworkV6 => ipBytes.Length == IPv6Length && buffer.Slice(IPv6Offset, IPv6Length).SequenceEqual(ipBytes),
            _ => false,
        };
    }

    public static bool SamePort(SocketAddress address, int port) => Port(address) == port;
}

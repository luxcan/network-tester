using System.Net;

namespace NetworkTester.Engine.Control;

/// <summary>Dual-mode sockets report IPv4 peers as <c>::ffff:a.b.c.d</c>: every address is normalised at the socket boundary (G9).</summary>
internal static class AddressNormalizer
{
    public static IPAddress Normalize(IPAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);
        return address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
    }

    public static IPEndPoint Normalize(EndPoint? endPoint) => endPoint is IPEndPoint ip
        ? new IPEndPoint(Normalize(ip.Address), ip.Port)
        : throw new InvalidOperationException("The socket has no IP end point.");
}

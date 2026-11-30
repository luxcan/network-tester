using System.Net.Sockets;

namespace NetworkTester.Protocol.Probes;

/// <summary>Probe sizes as UDP payload bytes (protocol.md P-8.2); the on-wire size adds the UDP and IP headers.</summary>
public static class ProbeLimits
{
    public const int HeaderBytes = ProbeCodec.HeaderLength;
    public const int LargeProbeBytes = 1_300;
    public const int MtuAckBytes = ProbeCodec.HeaderLength;
    public const int EchoMaxIPv4 = 1_472;
    public const int EchoMaxIPv6 = 1_452;
    public const int MtuMinIPv4 = 548;
    public const int MtuMaxIPv4 = 8_972;
    public const int MtuMinIPv6 = 1_232;
    public const int MtuMaxIPv6 = 8_952;
    public const int UdpHeaderBytes = 8;
    public const int IPv4HeaderBytes = 20;
    public const int IPv6HeaderBytes = 40;

    /// <summary>The P-12.2 length check: false for a length outside its type's range or a family other than IPv4/IPv6.</summary>
    public static bool IsValidLength(ProbeType type, AddressFamily family, int udpPayloadLength)
    {
        if (family is not (AddressFamily.InterNetwork or AddressFamily.InterNetworkV6))
        {
            return false;
        }

        var v4 = family == AddressFamily.InterNetwork;
        return type switch
        {
            ProbeType.Echo => udpPayloadLength >= HeaderBytes && udpPayloadLength <= (v4 ? EchoMaxIPv4 : EchoMaxIPv6),
            ProbeType.Mtu => udpPayloadLength >= (v4 ? MtuMinIPv4 : MtuMinIPv6) && udpPayloadLength <= (v4 ? MtuMaxIPv4 : MtuMaxIPv6),
            ProbeType.MtuAck => udpPayloadLength == MtuAckBytes,
            _ => false,
        };
    }

    /// <summary>Payload + 8 (UDP) + 20 (IPv4) or 40 (IPv6): the size the UI shows.</summary>
    public static int OnWireBytes(int udpPayloadLength, AddressFamily family)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(udpPayloadLength);
        return udpPayloadLength + UdpHeaderBytes + IpHeaderBytes(family);
    }

    /// <summary>The large echo probe: 1,300 B clamped to the family maximum.</summary>
    public static int LargeProbeFor(AddressFamily family) => Math.Min(LargeProbeBytes, EchoMax(family));

    private static int EchoMax(AddressFamily family) => family switch
    {
        AddressFamily.InterNetwork => EchoMaxIPv4,
        AddressFamily.InterNetworkV6 => EchoMaxIPv6,
        _ => throw new ArgumentOutOfRangeException(nameof(family), family, "Only IPv4 and IPv6."),
    };

    private static int IpHeaderBytes(AddressFamily family) => family switch
    {
        AddressFamily.InterNetwork => IPv4HeaderBytes,
        AddressFamily.InterNetworkV6 => IPv6HeaderBytes,
        _ => throw new ArgumentOutOfRangeException(nameof(family), family, "Only IPv4 and IPv6."),
    };
}

namespace NetworkTester.Engine.HostMetrics;

/// <summary>
/// The header bytes a card counts on top of the payload the app counts (PRP 13 G6), added when test bytes are put in
/// the <see cref="TestTrafficMeter"/>, so "other traffic" (card octets − test bytes) does not go positive by the
/// overhead alone. Estimates: Ethernet 14 B, IPv4 20 B (a probe's family is not recorded with it), UDP 8 B, TCP 20 B,
/// one segment per 1,460 B. The M-17 threshold (≥ 10 % of the rate or ≥ 10 Mbit/s) absorbs the residue.
/// </summary>
internal static class WireOverhead
{
    public const int EthernetBytes = 14;
    public const int UdpDatagramBytes = EthernetBytes + 20 + 8;
    public const int TcpSegmentBytes = EthernetBytes + 20 + 20;
    public const int TcpMssBytes = 1_460;

    /// <summary>UDP payload of <paramref name="datagrams"/> datagrams → bytes on the card.</summary>
    public static long Udp(long payloadBytes, long datagrams)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(payloadBytes);
        ArgumentOutOfRangeException.ThrowIfNegative(datagrams);
        return payloadBytes + (datagrams * UdpDatagramBytes);
    }

    /// <summary>TCP payload → bytes on the card (full-size segments).</summary>
    public static long Tcp(long payloadBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(payloadBytes);
        return payloadBytes + ((payloadBytes + TcpMssBytes - 1) / TcpMssBytes * TcpSegmentBytes);
    }
}

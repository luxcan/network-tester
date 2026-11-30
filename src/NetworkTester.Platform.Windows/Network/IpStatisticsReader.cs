using NetworkTester.Platform.Windows.Interop;

namespace NetworkTester.Platform.Windows.Network;

/// <summary>
/// System-wide UDP receive errors (incl. buffer overflow) and TCP segments sent / retransmitted, IPv4 and IPv6 summed,
/// from <c>GetUdpStatisticsEx</c> / <c>GetTcpStatisticsEx</c> (M-20). The counters are 32-bit and wrap, so only
/// deltas are used, by unsigned subtraction. A family that cannot be read (IPv6 off) counts 0. The reader keeps no
/// previous read: each caller keeps its own (<see cref="Deltas"/>), so concurrent samplers each see the full growth.
/// </summary>
internal sealed class IpStatisticsReader
{
    private const double PercentPerUnit = 100;

    private readonly Func<Counters> _read;

    public IpStatisticsReader()
        : this(ReadSystem)
    {
    }

    /// <summary>Tests script the raw counters.</summary>
    internal IpStatisticsReader(Func<Counters> read)
    {
        ArgumentNullException.ThrowIfNull(read);
        _read = read;
    }

    /// <summary>A 32-bit counter's growth from <paramref name="previous"/> to <paramref name="current"/>, across one wrap.</summary>
    public static long Delta(uint previous, uint current) => unchecked(current - previous);

    /// <summary>Retransmitted segments as % of segments sent; 0 when nothing was sent.</summary>
    public static double RetransmitPercent(long retransmitted, long sent) =>
        sent <= 0 ? 0 : Math.Clamp(retransmitted * PercentPerUnit / sent, 0, PercentPerUnit);

    /// <summary>UDP receive drops and the TCP retransmit % from <paramref name="previous"/> to <paramref name="current"/>.</summary>
    public static (long UdpReceiveDrops, double TcpRetransmitPct) Deltas(Counters previous, Counters current)
    {
        var drops = Delta(previous.UdpErrors4, current.UdpErrors4) + Delta(previous.UdpErrors6, current.UdpErrors6);
        var sent = Delta(previous.OutSegs4, current.OutSegs4) + Delta(previous.OutSegs6, current.OutSegs6);
        var retransmitted = Delta(previous.Retrans4, current.Retrans4) + Delta(previous.Retrans6, current.Retrans6);
        return (drops, RetransmitPercent(retransmitted, sent));
    }

    /// <summary>The raw cumulative counters now.</summary>
    public Counters Read() => _read();

    private static Counters ReadSystem()
    {
        var udp4 = HostMetricsNativeMethods.GetUdpStatisticsEx(out var u4, HostMetricsNativeMethods.AfInet) == HostMetricsNativeMethods.NoError ? u4 : default;
        var udp6 = HostMetricsNativeMethods.GetUdpStatisticsEx(out var u6, HostMetricsNativeMethods.AfInet6) == HostMetricsNativeMethods.NoError ? u6 : default;
        var tcp4 = HostMetricsNativeMethods.GetTcpStatisticsEx(out var t4, HostMetricsNativeMethods.AfInet) == HostMetricsNativeMethods.NoError ? t4 : default;
        var tcp6 = HostMetricsNativeMethods.GetTcpStatisticsEx(out var t6, HostMetricsNativeMethods.AfInet6) == HostMetricsNativeMethods.NoError ? t6 : default;
        return new Counters(udp4.InErrors, udp6.InErrors, tcp4.OutSegs, tcp6.OutSegs, tcp4.RetransSegs, tcp6.RetransSegs);
    }

    /// <summary>The raw 32-bit counters of one read.</summary>
    internal readonly record struct Counters(uint UdpErrors4, uint UdpErrors6, uint OutSegs4, uint OutSegs6, uint Retrans4, uint Retrans6);
}

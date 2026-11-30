using NetworkTester.Domain.Formatting;
using NetworkTester.Domain.HostMetrics;

namespace NetworkTester.App.Features.RunDetail;

/// <summary>
/// Pure: the seven "Both devices, per second" rows (RunDetail.dc.html, M-20). Rates are the last second; errors,
/// discards and drops are summed over the run (§ 8 Q13); a side without samples reads "—". Sparklines are decimated to at
/// most <see cref="MaxSparkPoints"/> by bucket maximum (CPU and NIC load are not percentiles; the max keeps spikes visible).
/// </summary>
public static class HostMetricRows
{
    public const int MaxSparkPoints = 100;

    private const double BitsPerMegabit = 1e6;
    private const int Rows = 7;

    private static readonly string[] s_labels =
    [
        "CPU total · busiest core",
        "Network Tester's own CPU",
        "Network card · now in / out",
        "Other traffic on the PC",
        "Card errors · discards",
        "UDP receive drops · TCP retransmits",
        "Connection",
    ];

    public static IReadOnlyList<HostMetricRowViewModel> Build(IReadOnlyList<HostMetricsSample> local, IReadOnlyList<HostMetricsSample> peer)
    {
        ArgumentNullException.ThrowIfNull(local);
        ArgumentNullException.ThrowIfNull(peer);
        var (localTexts, localCpu, localNic) = Side(local);
        var (peerTexts, peerCpu, peerNic) = Side(peer);
        return
        [
            .. Enumerable.Range(0, Rows).Select(i => new HostMetricRowViewModel(
                s_labels[i],
                localTexts[i],
                i == 0 ? localCpu : i == 2 ? localNic : null,
                peerTexts[i],
                i == 0 ? peerCpu : i == 2 ? peerNic : null,
                SparkIsNic: i == 2)),
        ];
    }

    /// <summary>At most <paramref name="maxPoints"/> values: each bucket of consecutive values becomes its maximum.</summary>
    public static IReadOnlyList<double> Decimate(IReadOnlyList<double> values, int maxPoints = MaxSparkPoints)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxPoints);
        if (values.Count <= maxPoints)
        {
            return [.. values];
        }

        var bucket = (int)Math.Ceiling(values.Count / (double)maxPoints);
        return [.. values.Chunk(bucket).Select(chunk => chunk.Max())];
    }

    private static (string[] Texts, IReadOnlyList<double>? Cpu, IReadOnlyList<double>? Nic) Side(IReadOnlyList<HostMetricsSample> samples)
    {
        if (samples.Count == 0)
        {
            return ([.. Enumerable.Repeat(DisplayText.Dash, Rows)], null, null);
        }

        var last = samples[^1];
        string[] texts =
        [
            DisplayText.Percent(last.CpuTotalPct) + " · " + DisplayText.Percent(last.BusiestCorePct),
            DisplayText.Percent(last.OwnCpuPct),
            NicText(last),
            DisplayText.Mbps(last.OtherTrafficBps / BitsPerMegabit),
            DisplayText.Count(samples.Sum(s => s.NicErrors)) + " · " + DisplayText.Count(samples.Sum(s => s.NicDiscards)),
            DisplayText.Count(samples.Sum(s => s.UdpReceiveDrops)) + " · " + DisplayText.Percent(last.TcpRetransmitPct, 2),
            ConnectionText(last),
        ];
        return (
            texts,
            Decimate([.. samples.Select(s => s.BusiestCorePct)]),
            Decimate([.. samples.Select(s => (s.InBps + s.OutBps) / BitsPerMegabit)]));
    }

    /// <summary>"Ethernet 1 Gbit/s · 12 / 401 Mbit/s" ("half duplex" after the speed only when the card says so).</summary>
    private static string NicText(HostMetricsSample sample)
    {
        var card = sample.NicSpeedBps > 0 ? sample.NicName + " " + DisplayText.LinkSpeed(sample.NicSpeedBps) : sample.NicName;
        if (sample.FullDuplex == false)
        {
            card += " half duplex";
        }

        return card + " · " + DisplayText.MbpsPair(sample.InBps / BitsPerMegabit, sample.OutBps / BitsPerMegabit);
    }

    /// <summary>"Wired · no VPN client · clock synced ±0.8 ms", "Wi-Fi 62 % · …", "VPN client adapter · …".</summary>
    private static string ConnectionText(HostMetricsSample sample)
    {
        var kind = sample.Connection switch
        {
            ConnectionKind.Wired => "Wired",
            ConnectionKind.WiFi => sample.WifiSignalPct is { } signal ? "Wi-Fi " + DisplayText.Percent(signal) : "Wi-Fi",
            ConnectionKind.Vpn => "VPN client adapter",
            _ => "Unknown connection",
        };
        if (sample.Connection != ConnectionKind.Vpn)
        {
            kind += sample.VpnAdapterInPath ? " · VPN client adapter" : " · no VPN client";
        }

        return string.IsNullOrWhiteSpace(sample.ClockText) ? kind : kind + " · clock " + LowerFirst(sample.ClockText);
    }

    private static string LowerFirst(string text) => char.ToLowerInvariant(text[0]) + text[1..];
}

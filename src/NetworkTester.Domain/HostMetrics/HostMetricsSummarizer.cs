namespace NetworkTester.Domain.HostMetrics;

/// <summary>Per-second host samples → one <see cref="HostSideSummary"/> per device (PRP 13). Pure.</summary>
public static class HostMetricsSummarizer
{
    private const double PercentPerUnit = 100;

    /// <summary>The peer side is null when it sent no samples (an older peer without <c>host-metrics-v1</c>).</summary>
    public static HostMetricsSummary Summarize(
        IReadOnlyList<HostMetricsSample> local, IReadOnlyList<HostMetricsSample> peer, string localName, string peerName)
    {
        ArgumentNullException.ThrowIfNull(local);
        ArgumentNullException.ThrowIfNull(peer);
        ArgumentException.ThrowIfNullOrWhiteSpace(localName);
        ArgumentException.ThrowIfNullOrWhiteSpace(peerName);
        return new HostMetricsSummary(Side(local, localName), peer.Count == 0 ? null : Side(peer, peerName));
    }

    /// <summary>One device's samples; an empty list gives zeros and an unknown connection.</summary>
    public static HostSideSummary Side(IReadOnlyList<HostMetricsSample> samples, string deviceName)
    {
        ArgumentNullException.ThrowIfNull(samples);
        ArgumentException.ThrowIfNullOrWhiteSpace(deviceName);
        if (samples.Count == 0)
        {
            return new HostSideSummary(deviceName, 0, 0, 0, string.Empty, 0, null, 0, 0, 0, 0, 0, 0, ConnectionKind.Unknown, null, false);
        }

        var last = samples[^1];
        var named = samples.LastOrDefault(s => s.NicName.Length > 0) ?? last;
        var signals = samples.Where(s => s.WifiSignalPct is not null).Select(s => s.WifiSignalPct!.Value).ToList();
        return new HostSideSummary(
            deviceName,
            samples.Max(s => s.BusiestCorePct),
            samples.Max(s => s.BusiestCoreExPacingPct),
            samples.Max(s => s.OwnCpuPct),
            named.NicName,
            samples.Max(s => s.NicSpeedBps),
            samples.LastOrDefault(s => s.FullDuplex is not null)?.FullDuplex,
            samples.Max(NicLoadPct),
            samples.Sum(s => s.NicErrors),
            samples.Sum(s => s.NicDiscards),
            samples.Sum(s => s.UdpReceiveDrops),
            samples.Average(s => s.TcpRetransmitPct),
            samples.Max(s => (double)s.OtherTrafficBps),
            WorstConnection(samples),
            signals.Count == 0 ? null : signals.Min(),
            samples.Any(s => s.VpnAdapterInPath));
    }

    /// <summary>The busier direction of the card as % of its speed; 0 when the speed is unknown.</summary>
    public static double NicLoadPct(HostMetricsSample sample)
    {
        ArgumentNullException.ThrowIfNull(sample);
        return sample.NicSpeedBps <= 0 ? 0 : Math.Max(sample.InBps, sample.OutBps) * PercentPerUnit / sample.NicSpeedBps;
    }

    private static ConnectionKind WorstConnection(IReadOnlyList<HostMetricsSample> samples) =>
        samples.Any(s => s.Connection == ConnectionKind.Vpn) ? ConnectionKind.Vpn
        : samples.Any(s => s.Connection == ConnectionKind.WiFi) ? ConnectionKind.WiFi
        : samples[^1].Connection;
}

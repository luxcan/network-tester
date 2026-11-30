namespace NetworkTester.Domain.HostMetrics;

/// <summary>
/// One device's host metrics over a whole run (M-20, PRP 13): CPU peaks, the card, other traffic and the summed
/// counter deltas. <see cref="TcpRetransmitPct"/> is the mean of the per-second values; <see cref="Connection"/> is the
/// worst seen (VPN, then Wi-Fi, then the last known); <see cref="MaxNicLoadPct"/> is 0 when the card's speed is unknown.
/// </summary>
public sealed record HostSideSummary(
    string DeviceName,
    double MaxBusiestCorePct,
    double MaxBusiestCoreExPacingPct,
    double MaxOwnCpuPct,
    string NicName,
    long NicSpeedBps,
    bool? FullDuplex,
    double MaxNicLoadPct,
    long NicErrors,
    long NicDiscards,
    long UdpReceiveDrops,
    double TcpRetransmitPct,
    double MaxOtherTrafficBps,
    ConnectionKind Connection,
    int? MinWifiSignalPct,
    bool VpnAdapterInPath);

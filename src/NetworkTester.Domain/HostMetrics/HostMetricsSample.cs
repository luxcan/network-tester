namespace NetworkTester.Domain.HostMetrics;

/// <summary>
/// One second of one device's host metrics; counters are deltas over that second. <see cref="BusiestCorePct"/> is the
/// measured busiest core; the tool's own pacing threads are reported apart in <see cref="PacingCpuPct"/> (% of one
/// core, null = unknown, e.g. a peer on an older build) and taken out only by <see cref="BusiestCoreExPacingPct"/>, the
/// value the CPU-bound badge reads (FEATURES 2.3.0, 2.3.7, PRP 13 §8 Q3).
/// </summary>
public sealed record HostMetricsSample(
    long UtcTicks,
    double CpuTotalPct,
    double BusiestCorePct,
    double OwnCpuPct,
    string NicName,
    long NicSpeedBps,
    bool? FullDuplex,
    long InBps,
    long OutBps,
    long OtherTrafficBps,
    long NicErrors,
    long NicDiscards,
    long UdpReceiveDrops,
    double TcpRetransmitPct,
    ConnectionKind Connection,
    int? WifiSignalPct,
    bool VpnAdapterInPath,
    string ClockText,
    double? PacingCpuPct = null)
{
    /// <summary>
    /// The busiest core with the pacing threads' time taken out (PRP 13 G5): busiest − pacing (null counts as 0 %),
    /// floored at the total CPU, because the spinning thread's core is taken to be the busiest one and the next core is
    /// never below the average.
    /// </summary>
    public double BusiestCoreExPacingPct =>
        PacingCpuPct is double pacing && pacing > 0 ? Math.Max(BusiestCorePct - pacing, CpuTotalPct) : BusiestCorePct;
}

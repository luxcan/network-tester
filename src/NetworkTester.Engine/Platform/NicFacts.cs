using NetworkTester.Domain.HostMetrics;

namespace NetworkTester.Engine.Platform;

/// <summary>
/// The card the route to a peer leaves by, read once per run (<see cref="IHostMetricsSource.DescribeRouteTo"/>).
/// <see cref="SpeedBps"/> is nominal for virtual, teamed and VPN cards (0 = unknown); <see cref="FullDuplex"/> is null
/// when WMI did not answer in time.
/// </summary>
public sealed record NicFacts(
    string InterfaceId,
    string Name,
    long SpeedBps,
    bool? FullDuplex,
    ConnectionKind Connection,
    bool VpnAdapterInPath,
    int? WifiSignalPct)
{
    /// <summary>No route was found: the sample's NIC fields stay empty and its traffic 0.</summary>
    public static NicFacts None { get; } = new(string.Empty, string.Empty, 0, null, ConnectionKind.Unknown, false, null);
}

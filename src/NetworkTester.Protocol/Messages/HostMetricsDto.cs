using System.Text.Json.Serialization;
using NetworkTester.Domain.HostMetrics;

namespace NetworkTester.Protocol.Messages;

/// <summary>
/// Mirrors <see cref="HostMetricsSample"/> field for field, types included (protocol.md P-4.1); PRP 13 keeps
/// the two in step. <see cref="UtcTicks"/> is .NET ticks (100 ns since 0001-01-01 UTC), OS-neutral. The two
/// nullable members without a default are written even as null (the wire requires them). <see cref="PacingCpuPct"/>
/// (PRP 13) has a default and is omitted when null, so an older peer's frame without it reads as null ("unknown",
/// never 0) and an older peer ignores it (P-3).
/// </summary>
public sealed record HostMetricsDto(
    long UtcTicks,
    double CpuTotalPct,
    double BusiestCorePct,
    double OwnCpuPct,
    string NicName,
    long NicSpeedBps,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] bool? FullDuplex,
    long InBps,
    long OutBps,
    long OtherTrafficBps,
    long NicErrors,
    long NicDiscards,
    long UdpReceiveDrops,
    double TcpRetransmitPct,
    ConnectionKind Connection,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] int? WifiSignalPct,
    bool VpnAdapterInPath,
    string ClockText,
    double? PacingCpuPct = null);

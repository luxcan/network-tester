using NetworkTester.Domain.HostMetrics;
using NetworkTester.Protocol.Messages;

namespace NetworkTester.Engine.HostMetrics;

/// <summary>
/// A peer's <c>Progress.host</c> is wire input, so hostile (CLAUDE.md Conventions): it becomes a
/// <see cref="HostMetricsSample"/> (C-5) only when every value is one a real PC could report.
/// </summary>
internal static class HostSampleValidation
{
    public const int MaxTextLength = 256;

    private const double MaxPercent = 100;

    /// <summary>Two pacing threads can spin at once; more than 16 cores' worth is not a real reading.</summary>
    private const double MaxPacingPercent = 1_600;

    /// <summary>Percentages may round a hair over 100.</summary>
    private const double PercentSlack = 1;

    public static bool IsPlausible(HostMetricsDto dto)
    {
        ArgumentNullException.ThrowIfNull(dto);
        return dto.UtcTicks > 0
            && IsPercent(dto.CpuTotalPct) && IsPercent(dto.BusiestCorePct) && IsPercent(dto.OwnCpuPct) && IsPercent(dto.TcpRetransmitPct)
            && dto.NicName is { Length: <= MaxTextLength } && dto.ClockText is { Length: <= MaxTextLength }
            && dto.NicSpeedBps >= 0 && dto.InBps >= 0 && dto.OutBps >= 0 && dto.OtherTrafficBps >= 0
            && dto.NicErrors >= 0 && dto.NicDiscards >= 0 && dto.UdpReceiveDrops >= 0
            && Enum.IsDefined(dto.Connection)
            && dto.WifiSignalPct is null or (>= 0 and <= 100)
            && dto.PacingCpuPct is null or (>= 0 and <= MaxPacingPercent);
    }

    private static bool IsPercent(double value) => double.IsFinite(value) && value >= 0 && value <= MaxPercent + PercentSlack;
}

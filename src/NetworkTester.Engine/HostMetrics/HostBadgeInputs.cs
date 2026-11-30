using NetworkTester.Domain.Badges;
using NetworkTester.Domain.Findings;
using NetworkTester.Domain.HostMetrics;
using NetworkTester.Engine.Runs;

namespace NetworkTester.Engine.HostMetrics;

/// <summary>
/// The host-related <see cref="BadgeInputs"/> / <see cref="FindingsInput"/> fields, filled at test time (PRP 13 task 8):
/// both sides' per-second series with the pacing threads taken out of the busiest core (G5), the minimised / locked
/// facts, the self-test floor and the responder's received count. PRP 04 decides levels and words; nothing is judged here.
/// </summary>
internal static class HostBadgeInputs
{
    /// <summary>
    /// The series the badges and findings read: each sample's busiest core is
    /// <see cref="HostMetricsSample.BusiestCoreExPacingPct"/>, so a spinning pacing thread never reads as CPU-bound
    /// (a null pacing figure, an older peer, counts as 0 %). The stored samples keep the measured busiest core.
    /// </summary>
    public static IReadOnlyList<HostMetricsSample> ForBadges(IReadOnlyList<HostMetricsSample> samples)
    {
        ArgumentNullException.ThrowIfNull(samples);
        return [.. samples.Select(s => s.PacingCpuPct is > 0 ? s with { BusiestCorePct = s.BusiestCoreExPacingPct } : s)];
    }

    /// <summary>Host series, minimised / locked and the instrument floor (null: no self-test yet, the badge is not judged).</summary>
    public static BadgeInputs Fill(
        BadgeInputs inputs,
        IReadOnlyList<HostMetricsSample> local,
        IReadOnlyList<HostMetricsSample> peer,
        bool windowWasMinimised,
        bool sessionWasLocked,
        double? instrumentFloorMs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        return inputs with
        {
            LocalHost = ForBadges(local),
            PeerHost = ForBadges(peer),
            WindowWasMinimised = windowWasMinimised,
            SessionWasLocked = sessionWasLocked,
            InstrumentFloorMs = instrumentFloorMs is > 0 ? instrumentFloorMs : null,
        };
    }

    /// <summary>The second "Host receive drops" trigger: what the responder says it received, summed over echo tests.</summary>
    public static BadgeInputs WithResponderReceived(BadgeInputs inputs, ResponderReport? report)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        return report is null ? inputs : inputs with { ResponderReceived = (inputs.ResponderReceived ?? 0) + report.Received };
    }
}

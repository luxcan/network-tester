using NetworkTester.Domain;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Limits;
using NetworkTester.Domain.Specs;

namespace NetworkTester.Engine.Monitoring;

/// <summary>
/// The responder's own say over monitoring of a pair, applied before <see cref="LimitPolicy.Grant"/> (PRP 14 task 5):
/// refused when THIS device unticked "Continuous monitoring" for the pair; clamped to 1 pps when it marks the link
/// metered; refused when the request is not the monitoring shape (small probes only, at most 10 pps, at most one
/// segment), so the profile can never carry a heavier test past the light-session cap. A peer still never changes this
/// device's settings (P-9.6).
/// </summary>
internal static class MonitoringGrantRule
{
    public static Decision Apply(TestSpec requested, LinkSettings responderLink, string responderName)
    {
        ArgumentNullException.ThrowIfNull(requested);
        ArgumentNullException.ThrowIfNull(responderLink);
        ArgumentException.ThrowIfNullOrWhiteSpace(responderName);
        if (!responderLink.MonitoringEnabled)
        {
            return Decision.Refuse(TestRejectReason.Disabled, $"{responderName} has turned monitoring off for this pair");
        }

        if (requested is not UdpEchoSpec echo
            || echo.RatePps is < NetworkTesterDefaults.MonitoringMeteredRatePps or > NetworkTesterDefaults.MonitoringRatePps
            || echo.LargeEvery != 0
            || echo.SmallPayloadBytes != NetworkTesterDefaults.MonitoringProbeBytes
            || echo.Duration <= TimeSpan.Zero
            || echo.Duration > NetworkTesterDefaults.MonitoringSegmentLength + TimeSpan.FromMinutes(1))
        {
            return Decision.Refuse(
                TestRejectReason.NotAllowed,
                $"{responderName} accepts monitoring as 72 B probes at up to {NetworkTesterDefaults.MonitoringRatePps} pps, one hour at a time");
        }

        if (responderLink.Metered && echo.RatePps > NetworkTesterDefaults.MonitoringMeteredRatePps)
        {
            return new Decision(
                echo with { RatePps = NetworkTesterDefaults.MonitoringMeteredRatePps },
                $"{responderName} marks this link metered, so monitoring runs at 1 pps",
                null,
                null);
        }

        return new Decision(echo, null, null, null);
    }

    /// <summary>The spec to pass on to <see cref="LimitPolicy.Grant"/> with its extra reason, or the refusal.</summary>
    internal sealed record Decision(UdpEchoSpec? Spec, string? Reason, TestRejectReason? Reject, string? RejectDetail)
    {
        public static Decision Refuse(TestRejectReason reason, string detail) => new(null, null, reason, detail);
    }
}

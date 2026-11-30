using NetworkTester.Domain.Devices;

namespace NetworkTester.Engine.Monitoring;

/// <summary>
/// FEATURES 2.1: "Metered link" is pre-ticked when Windows says the route to the peer is metered - on a false → true
/// change of Windows' answer only, so an operator who unticked it is never overruled while Windows keeps saying the
/// same thing. <see cref="LinkSettings.MeteredReportedByWindows"/> remembers Windows' last answer.
/// </summary>
internal static class MeteredPreTick
{
    /// <summary>The settings to save, or null when nothing changes.</summary>
    public static LinkSettings? Apply(LinkSettings link, bool windowsSaysMetered)
    {
        ArgumentNullException.ThrowIfNull(link);
        if (windowsSaysMetered == link.MeteredReportedByWindows)
        {
            return null;
        }

        return windowsSaysMetered
            ? link with { Metered = true, MeteredReportedByWindows = true }
            : link with { MeteredReportedByWindows = false };
    }
}

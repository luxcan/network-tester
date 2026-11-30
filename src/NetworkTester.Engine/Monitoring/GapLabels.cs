using NetworkTester.Domain.Formatting;
using NetworkTester.Engine.Persistence;

namespace NetworkTester.Engine.Monitoring;

/// <summary>
/// The words a gap in monitoring history carries (FEATURES 2.4, LinkDetail chart, range CSV and Copy summary, PRP 19):
/// "app closed at DR-Site", "measuring host down", "Latency run in progress", "Outage 3 min". A gap is never just "no data"
/// (FEATURES 2.5 pitfall: that reads as an outage).
/// </summary>
public static class GapLabels
{
    /// <summary>The label of <paramref name="gap"/>; an open gap's length runs to <paramref name="nowUtc"/>.</summary>
    public static string Text(Gap gap, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(gap);
        return gap.Kind switch
        {
            GapKind.Outage => "Outage " + DisplayText.Span((gap.EndUtc ?? nowUtc) - gap.StartUtc),
            GapKind.AppClosed => string.IsNullOrWhiteSpace(gap.DeviceName) ? "app closed" : "app closed at " + gap.DeviceName,
            GapKind.HostDown => "measuring host down",
            GapKind.LowDisk => "low disk: raw samples paused",
            GapKind.LatencyRun => MonitoringService.LatencyRunInProgress,
            GapKind.UnderLoad => "under load",
            _ => throw new ArgumentOutOfRangeException(nameof(gap), gap.Kind, "Unknown gap kind."),
        };
    }
}

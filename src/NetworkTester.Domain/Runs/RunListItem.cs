using NetworkTester.Domain.Badges;
using NetworkTester.Domain.Formatting;
using NetworkTester.Domain.Profiles;

namespace NetworkTester.Domain.Runs;

/// <summary>One row of the link detail Runs table.</summary>
public sealed record RunListItem(
    RunId RunId,
    DateTimeOffset StartedUtc,
    ProfileKind Profile,
    string ProfileText,
    string SummaryText,
    string TrustText,
    Level TrustLevel,
    string StartedByText,
    string OutcomeText,
    Level OutcomeLevel)
{
    private const string PartSeparator = " · ";

    /// <summary>
    /// The row for a stored run (PRP 05 contract gap 5): "12.4 ms p50 · 0 % loss · 482 / 471 Mbit/s · +6 ms under
    /// load", the trust text of its badges, "a.lee (reported by HQ)" and the outcome text (LinkDetail mockup).
    /// </summary>
    public static RunListItem From(Run run)
    {
        ArgumentNullException.ThrowIfNull(run);
        var (trustText, trustLevel) = TrustBadgeEvaluator.TrustText(run.Badges);
        return new RunListItem(
            run.Id,
            run.StartedUtc,
            run.Profile,
            ProfileName(run.Profile),
            Summary(run.Summary),
            trustText,
            trustLevel,
            run.StartedBy.ReportedByText,
            run.Outcome.DisplayText,
            run.Outcome.Level);
    }

    /// <summary>The profile as the Run test modal names it.</summary>
    public static string ProfileName(ProfileKind profile) => profile switch
    {
        ProfileKind.QuickCheck => "Quick check",
        ProfileKind.Latency => "Latency",
        ProfileKind.Throughput => "Throughput",
        ProfileKind.CommissionLink => "Commission link",
        ProfileKind.Monitoring => "Monitoring",
        ProfileKind.SelfTest => "Self-test",
        _ => throw new ArgumentOutOfRangeException(nameof(profile), profile, "Unknown profile."),
    };

    private static string Summary(RunSummary summary)
    {
        var parts = new List<string>();
        if (summary.Latency is { } latency)
        {
            if (latency.Small.P50Ms is { } p50)
            {
                parts.Add(DisplayText.Ms(p50) + " p50");
            }

            if (latency.SmallLoss.LossPercent is { } loss)
            {
                parts.Add(DisplayText.PercentShort(loss) + " loss");
            }
        }

        if (summary.Throughput is { } throughput)
        {
            var forward = throughput.Forward?.GoodputMbps;
            var reverse = throughput.Reverse?.GoodputMbps;
            if (forward is { } f && reverse is { } r)
            {
                parts.Add(DisplayText.MbpsPair(f, r));
            }
            else if ((forward ?? reverse) is { } single)
            {
                parts.Add(DisplayText.Mbps(single));
            }
        }

        if (summary.UnderLoad is { } underLoad
            && MaxOf(underLoad.ForwardIncreaseMs, underLoad.ReverseIncreaseMs) is { } increase)
        {
            parts.Add((increase >= 0 ? "+" : "−") + DisplayText.MsShort(Math.Abs(increase)) + " under load");
        }

        return parts.Count == 0 ? DisplayText.Dash : string.Join(PartSeparator, parts);
    }

    private static double? MaxOf(double? a, double? b) => a is { } x && b is { } y ? Math.Max(x, y) : a ?? b;
}

using NetworkTester.Domain.Formatting;
using NetworkTester.Domain.Statistics;
using NetworkTester.Engine.Monitoring;

namespace NetworkTester.App.Features.LinkDetail;

/// <summary>
/// Pure: Link detail's five KPI cards (LinkDetail.dc.html, PRP 19 § 5) from the range totals PRP 14's
/// <see cref="LinkHistory"/> already aggregates (merged histograms, never averaged percentiles, M-2.2; M-3 gating). Every
/// number goes through <see cref="DisplayText"/>; directions are full device names (§ 8 Q1).
/// </summary>
internal static class LinkDetailKpis
{
    public const string TooFewForP99 = "Too few samples for p99";
    public const string TooFewForP95AndP99 = "Too few samples for p95 and p99";
    private const string Separator = " · ";

    /// <summary>"RTT p50 · last hour": min / p95 / p99 below, a gated percentile "—" with its tooltip.</summary>
    public static KpiCardViewModel Rtt(LinkHistory.Totals totals, string rangeWords)
    {
        ArgumentNullException.ThrowIfNull(totals);
        var sub = totals.Sent == 0
            ? null
            : "min " + Number(totals.MinMs) + Separator + "p95 " + Number(totals.P95.Value) + Separator + "p99 " + Number(totals.P99.Value);
        var tip = totals.P95.TooFewSamples ? TooFewForP95AndP99 : totals.P99.TooFewSamples ? TooFewForP99 : null;
        return new KpiCardViewModel("RTT p50 · " + rangeWords, Ms(totals.P50.Value), sub, null, sub is null ? null : tip);
    }

    /// <summary>"0.00 %" over "0 of 36,000 · HQ → Branch-02 0 · Branch-02 → HQ 0" (the split left out when unknown).</summary>
    public static KpiCardViewModel Loss(LinkHistory.Totals totals, string measuring, string other)
    {
        ArgumentNullException.ThrowIfNull(totals);
        string? sub = null;
        if (totals.Sent > 0)
        {
            sub = DisplayText.CountOf(totals.Lost, totals.Sent);
            if (totals.LostForward is { } forward && totals.LostReverse is { } reverse)
            {
                sub += Separator + DisplayText.Direction(measuring, other) + " " + DisplayText.Count(forward)
                    + Separator + DisplayText.Direction(other, measuring) + " " + DisplayText.Count(reverse);
            }
        }

        return new KpiCardViewModel("Loss", DisplayText.LossPercent(totals.Lost, totals.Sent), sub, null, null);
    }

    /// <summary>"0.9 ms" over "Delay spread 6.5 ms" (p99 − min, M-7), "Delay spread —" with a tooltip when p99 is gated.</summary>
    public static KpiCardViewModel Jitter(LinkHistory.Totals totals)
    {
        ArgumentNullException.ThrowIfNull(totals);
        var spread = totals.DelaySpreadMs;
        return new KpiCardViewModel("RTT jitter", Ms(totals.JitterMeanMs), "Delay spread " + Ms(spread.Value), null,
            spread.TooFewSamples ? TooFewForP99 : null);
    }

    /// <summary>"HQ → Branch-02 +0.3 ms" / "Branch-02 → HQ +0.2 ms"; "—" when the history has no directional delay (PRP 14 G3).</summary>
    public static KpiCardViewModel DelayVariation(LinkHistory.Totals totals, string measuring, string other)
    {
        ArgumentNullException.ThrowIfNull(totals);
        var direction = totals.ByDirection;
        return new KpiCardViewModel(
            "Delay variation by direction",
            null,
            DisplayText.Direction(measuring, other) + " " + Signed(direction?.ForwardVariationP50Ms),
            DisplayText.Direction(other, measuring) + " " + Signed(direction?.ReverseVariationP50Ms),
            null);
    }

    /// <summary>"Last throughput · 09:12" (today; else "Yesterday 17:40", "12 Nov"), this device → peer first; none yet says so.</summary>
    public static KpiCardViewModel LastThroughput(LinkHistory.Totals totals, string localName, string peerName, DateTimeOffset nowUtc, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(totals);
        if (totals.LastThroughputUtc is not { } at)
        {
            return new KpiCardViewModel("Last throughput", null, "No throughput test yet", null, null);
        }

        var when = DisplayText.Date(at, nowUtc, zone) == DisplayText.Date(nowUtc, nowUtc, zone)
            ? DisplayText.TimeOfDay(at, zone)
            : DisplayText.WallTime(at, nowUtc, zone);
        return new KpiCardViewModel(
            "Last throughput · " + when,
            null,
            DisplayText.Direction(localName, peerName) + " " + Mbps(totals.LastForwardMbps),
            DisplayText.Direction(peerName, localName) + " " + Mbps(totals.LastReverseMbps),
            null);
    }

    private static string Ms(double? ms) => ms is { } value ? DisplayText.Ms(value) : DisplayText.Dash;

    private static string Number(double? ms) => ms is { } value ? DisplayText.MsNumber(value) : DisplayText.Dash;

    private static string Mbps(double? mbps) => mbps is { } value ? DisplayText.Mbps(value) : DisplayText.Dash;

    private static string Signed(PercentileValue? value) => value?.Value is { } ms ? DisplayText.SignedMs(ms) : DisplayText.Dash;
}

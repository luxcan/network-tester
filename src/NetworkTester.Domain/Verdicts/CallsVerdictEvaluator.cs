using NetworkTester.Domain.Badges;
using NetworkTester.Domain.Formatting;
using NetworkTester.Domain.Latency;
using NetworkTester.Domain.Profiles;

namespace NetworkTester.Domain.Verdicts;

/// <summary>
/// The Calls verdict (M-15) on small-probe statistics: loss, gap, RTT p95, PDV, then per-direction jitter each way
/// (never RTT jitter, which sums both legs). The first failure is named; a metric that cannot be judged makes the
/// verdict amber. The thresholds are passed in, so a stored run is never judged with a later set.
/// </summary>
public static class CallsVerdictEvaluator
{
    public const string NoEchoesText = "Not good for calls: no echoes";

    private const string FailPrefix = "Not good for calls: ";
    private const string PassPrefix = "Good for calls: ";
    private const string PassIdlePrefix = "Good for calls when idle: ";
    private const string NotJudgedSeparator = " · ";
    private const string LossNotJudged = "Loss not judged: no samples";
    private const string RttP95NotJudged = "RTT p95 not judged: too few samples";
    private const string PdvNotJudged = "PDV not judged: too few samples";
    private const string JitterNotJudged = "Per-direction jitter not judged: no responder timestamps";

    /// <summary>
    /// Judges <paramref name="latency"/>. Forward jitter is named "<paramref name="initiatorName"/> →
    /// <paramref name="responderName"/>".
    /// </summary>
    public static CallsVerdict Evaluate(
        LatencySummary latency, CallsThresholds thresholds, ProfileKind profile, string initiatorName, string responderName)
    {
        ArgumentNullException.ThrowIfNull(latency);
        ArgumentNullException.ThrowIfNull(thresholds);
        ArgumentException.ThrowIfNullOrWhiteSpace(initiatorName);
        ArgumentException.ThrowIfNullOrWhiteSpace(responderName);

        if (latency.NoEchoes)
        {
            return new CallsVerdict(false, Level.Red, CallsMetric.Loss, NoEchoesText, [NoEchoesText], []);
        }

        var failures = new List<(CallsMetric Metric, string Text)>();
        var notJudged = new List<string>();
        var loss = latency.SmallLoss;

        if (loss.LossPercent is { } lossPercent)
        {
            if (lossPercent >= thresholds.MaxLossPercent)
            {
                failures.Add((CallsMetric.Loss,
                    "loss " + DisplayText.PercentShort(lossPercent) + ", limit " + DisplayText.PercentShort(thresholds.MaxLossPercent)));
            }
        }
        else
        {
            notJudged.Add(LossNotJudged);
        }

        if (loss.LongestGapMs > thresholds.MaxGapMs)
        {
            failures.Add((CallsMetric.Gap, "gap " + DisplayText.MsShort(loss.LongestGapMs) + Limit(thresholds.MaxGapMs)));
        }

        var p95 = latency.Small.P95Ms.Value;
        if (p95 is { } p95Ms)
        {
            if (p95Ms >= thresholds.MaxRttP95Ms)
            {
                failures.Add((CallsMetric.RttP95, "RTT p95 " + DisplayText.MsShort(p95Ms) + Limit(thresholds.MaxRttP95Ms)));
            }
        }
        else
        {
            notJudged.Add(RttP95NotJudged);
        }

        if (latency.Small.PdvMs.Value is { } pdvMs)
        {
            if (pdvMs >= thresholds.MaxPdvMs)
            {
                failures.Add((CallsMetric.Pdv, "PDV " + DisplayText.MsShort(pdvMs) + Limit(thresholds.MaxPdvMs)));
            }
        }
        else
        {
            notJudged.Add(PdvNotJudged);
        }

        var forward = latency.Directional?.ForwardJitterMs;
        var reverse = latency.Directional?.ReverseJitterMs;
        if (forward is { } forwardMs && forwardMs >= thresholds.MaxDirectionalJitterMs)
        {
            failures.Add((CallsMetric.ForwardJitter, Jitter(initiatorName, responderName, forwardMs, thresholds)));
        }

        if (reverse is { } reverseMs && reverseMs >= thresholds.MaxDirectionalJitterMs)
        {
            failures.Add((CallsMetric.ReverseJitter, Jitter(responderName, initiatorName, reverseMs, thresholds)));
        }

        if (forward is null || reverse is null)
        {
            notJudged.Add(JitterNotJudged);
        }

        if (failures.Count > 0)
        {
            var texts = failures.Select(f => FailPrefix + f.Text).ToArray();
            return new CallsVerdict(false, Level.Red, failures[0].Metric, texts[0], texts, notJudged);
        }

        var pass = PassText(latency, profile, p95);
        return notJudged.Count == 0
            ? new CallsVerdict(true, Level.Green, null, pass, [], [])
            : new CallsVerdict(false, Level.Amber, null, pass + NotJudgedSeparator + string.Join(NotJudgedSeparator, notJudged), [], notJudged);
    }

    private static string Limit(double limit) => ", limit " + DisplayText.NumberShort(limit);

    private static string Jitter(string from, string to, double jitterMs, CallsThresholds thresholds) =>
        DisplayText.Direction(from, to) + " jitter " + DisplayText.MsShort(jitterMs) + Limit(thresholds.MaxDirectionalJitterMs);

    /// <summary>
    /// "Good for calls: 4.1 ms median, no loss" (Quick check / Latency, no loss) or "Good for calls when idle: p95
    /// 14.1 ms, 1 of 2,900 lost, no gap over 20 ms" ("…, no loss" when nothing was lost). A part that has no value is
    /// left out; the not-judged phrase says why.
    /// </summary>
    private static string PassText(LatencySummary latency, ProfileKind profile, double? p95)
    {
        var loss = latency.SmallLoss;
        var lossJudged = loss.LossPercent is not null;
        var lostOrLate = loss.Lost + loss.Late;
        var noLoss = lossJudged && lostOrLate == 0;

        if (noLoss && profile is (ProfileKind.QuickCheck or ProfileKind.Latency) && latency.Small.P50Ms is { } p50)
        {
            return PassPrefix + DisplayText.MsShort(p50) + " median, no loss";
        }

        var parts = new List<string>();
        if (p95 is { } p95Ms)
        {
            parts.Add("p95 " + DisplayText.MsShort(p95Ms));
        }

        if (noLoss)
        {
            parts.Add("no loss");
        }
        else
        {
            if (lossJudged)
            {
                parts.Add(DisplayText.CountOf(lostOrLate, loss.Denominator) + " lost");
            }

            parts.Add("no gap over " + DisplayText.MsShort(loss.LongestGapMs));
        }

        return PassIdlePrefix + string.Join(", ", parts);
    }
}

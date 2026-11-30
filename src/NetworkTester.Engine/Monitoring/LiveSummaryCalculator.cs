using NetworkTester.Domain;
using NetworkTester.Domain.Latency;
using NetworkTester.Domain.Statistics;
using NetworkTester.Engine.Peers;

namespace NetworkTester.Engine.Monitoring;

/// <summary>
/// The Devices row's live figures (FEATURES 2.2, Main.dc.html "live values cover the last 5 minutes"): over the newest
/// 5 minute rollups of the pair from the last 30 minutes, own or shared. RTT p50 from the MERGED histogram (G6, never an
/// average of medians) and jitter as the received-weighted mean of the minutes' means, both without "under load"
/// minutes; loss over every minute. Stale once the newest minute ended more than 2 min ago. The last throughput run's
/// directions and time ride along. Null when there is neither a recent minute nor a throughput run.
/// </summary>
internal static class LiveSummaryCalculator
{
    private const int MinutesShown = 5;
    private const double Median = 50;
    private const double MicrosecondsPerMs = 1_000;

    public static LiveLinkSummary? Compute(IReadOnlyList<MinuteRollup> rollups, LastThroughput? throughput, DateTimeOffset nowUtc, string measuredByDevice)
    {
        ArgumentNullException.ThrowIfNull(rollups);
        ArgumentException.ThrowIfNullOrWhiteSpace(measuredByDevice);
        var recent = rollups
            .Where(r => !r.IsHourly && r.MinuteUtc >= nowUtc - NetworkTesterDefaults.MonitoringLiveMaxAge && r.MinuteUtc <= nowUtc)
            .OrderByDescending(r => r.MinuteUtc)
            .Take(MinutesShown)
            .ToList();
        if (recent.Count == 0 && throughput is null)
        {
            return null;
        }

        long sent = 0, received = 0, jitterWeight = 0;
        var jitterSum = 0.0;
        var histogram = new LogHistogram();
        foreach (var minute in recent)
        {
            sent += minute.Sent;
            received += minute.Received;
            if (minute.UnderLoad)
            {
                continue;
            }

            histogram.MergeBytes(minute.HistogramBytes);
            if (minute.JitterMeanUs is { } jitter)
            {
                jitterSum += (double)jitter * minute.Received;
                jitterWeight += minute.Received;
            }
        }

        var lost = sent - received;
        var asOf = recent.Count > 0 ? recent[0].MinuteUtc.AddMinutes(1) : throughput!.AtUtc;
        return new LiveLinkSummary(
            histogram.ValueAtPercentile(Median) is { } p50Us ? p50Us / MicrosecondsPerMs : null,
            sent == 0 ? null : lost * 100.0 / sent,
            lost,
            sent,
            jitterWeight == 0 ? null : jitterSum / jitterWeight / MicrosecondsPerMs,
            throughput?.ForwardMbps,
            throughput?.ReverseMbps,
            throughput?.AtUtc,
            asOf,
            IsStale(asOf, nowUtc),
            measuredByDevice);
    }

    /// <summary>A live value without a new minute for more than 2 min is stale, and never shown green (FEATURES 2.2).</summary>
    public static bool IsStale(DateTimeOffset asOfUtc, DateTimeOffset nowUtc) => nowUtc - asOfUtc > NetworkTesterDefaults.MonitoringStaleAfter;

    /// <summary>The newest Throughput or Commission link run of the pair: its two directions (Mbit/s) and when it ran.</summary>
    internal sealed record LastThroughput(DateTimeOffset AtUtc, double? ForwardMbps, double? ReverseMbps);
}

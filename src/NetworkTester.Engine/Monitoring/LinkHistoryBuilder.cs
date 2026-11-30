using NetworkTester.Domain;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Latency;
using NetworkTester.Domain.Statistics;
using NetworkTester.Engine.Persistence;

namespace NetworkTester.Engine.Monitoring;

/// <summary>
/// <see cref="LinkHistory"/> from stored rows (PRP 14 § History): minute points straight from the rollups for ranges up to
/// 24 h, otherwise one point per hour from the hour's minute histograms merged (or the stored hourly row past 30 days).
/// Every percentile comes from <see cref="LogHistogram"/> merges (G6), gated by M-3 (G7: a 1 pps minute's p95 is "too
/// few samples", never interpolated).
/// </summary>
internal static class LinkHistoryBuilder
{
    private const double MicrosecondsPerMs = 1_000;

    public static LinkHistory Build(
        DeviceId peer,
        DateTimeOffset fromUtc,
        DateTimeOffset toUtc,
        IReadOnlyList<MinuteRollup> rollups,
        IReadOnlyList<Gap> gaps,
        LiveSummaryCalculator.LastThroughput? throughput,
        string measuredBy,
        int ratePps,
        bool isMeasuredHere)
    {
        ArgumentNullException.ThrowIfNull(rollups);
        ArgumentNullException.ThrowIfNull(gaps);
        ArgumentException.ThrowIfNullOrWhiteSpace(measuredBy);
        if (toUtc <= fromUtc)
        {
            throw new ArgumentOutOfRangeException(nameof(toUtc), "A history range ends after it starts.");
        }

        var minutes = toUtc - fromUtc <= NetworkTesterDefaults.MonitoringHistoryMinuteRangeMax;
        var rows = minutes
            ? rollups.OrderBy(r => r.MinuteUtc).ToList()
            : [.. rollups.GroupBy(r => HourOf(r.MinuteUtc)).OrderBy(g => g.Key).Select(g => IntervalAggregator.MergeToHour([.. g]))];
        return new LinkHistory(
            peer,
            fromUtc,
            toUtc,
            minutes ? TimeSpan.FromMinutes(1) : TimeSpan.FromHours(1),
            [.. rows.Select(PointOf)],
            gaps,
            TotalsOf(rollups, throughput),
            MeasuredText(measuredBy, ratePps),
            isMeasuredHere);
    }

    /// <summary>"Measured from HQ · 10 pps · 72 B" (LinkDetail.dc.html).</summary>
    public static string MeasuredText(string initiatorName, int ratePps) =>
        $"Measured from {initiatorName} · {ratePps} pps · {NetworkTesterDefaults.MonitoringProbeBytes} B";

    private static LinkHistory.Point PointOf(MinuteRollup row)
    {
        var histogram = LogHistogram.FromBytes(row.HistogramBytes);
        var p95 = histogram.GatedValueAtPercentile(95);
        return new LinkHistory.Point(
            row.MinuteUtc,
            Ms(histogram.GatedValueAtPercentile(5).Value),
            Ms(histogram.ValueAtPercentile(50)),
            Ms(p95.Value),
            p95.TooFewSamples,
            row.Sent,
            row.Sent - row.Received,
            row.UnderLoad,
            row.Label);
    }

    private static LinkHistory.Totals TotalsOf(IReadOnlyList<MinuteRollup> rows, LiveSummaryCalculator.LastThroughput? throughput)
    {
        var histogram = new LogHistogram();
        long sent = 0, received = 0, jitterWeight = 0;
        long? forward = 0, reverse = 0;
        long? minUs = null;
        var jitterSum = 0.0;
        foreach (var row in rows)
        {
            histogram.MergeBytes(row.HistogramBytes);
            sent += row.Sent;
            received += row.Received;
            forward += row.LostForward;
            reverse += row.LostReverse;
            minUs = row.MinUs is { } m ? Math.Min(minUs ?? m, m) : minUs;
            if (row.JitterMeanUs is { } jitter)
            {
                jitterSum += (double)jitter * row.Received;
                jitterWeight += row.Received;
            }
        }

        var minMs = minUs / MicrosecondsPerMs;
        var p99 = InMs(histogram.GatedValueAtPercentile(99));
        var spread = p99.Value is { } high && minMs is { } low ? PercentileValue.Of(high - low) : p99;
        return new LinkHistory.Totals(
            minMs,
            InMs(histogram.GatedValueAtPercentile(50)),
            InMs(histogram.GatedValueAtPercentile(95)),
            p99,
            spread,
            sent,
            sent - received,
            rows.Count == 0 ? null : forward,
            rows.Count == 0 ? null : reverse,
            jitterWeight == 0 ? null : jitterSum / jitterWeight / MicrosecondsPerMs,
            ByDirection: null,
            throughput?.AtUtc,
            throughput?.ForwardMbps,
            throughput?.ReverseMbps);
    }

    private static double? Ms(double? us) => us / MicrosecondsPerMs;

    private static PercentileValue InMs(PercentileValue us) => us.Value is { } v ? PercentileValue.Of(v / MicrosecondsPerMs) : us;

    private static DateTimeOffset HourOf(DateTimeOffset utc)
    {
        var u = utc.ToUniversalTime();
        return new DateTimeOffset(u.Year, u.Month, u.Day, u.Hour, 0, 0, TimeSpan.Zero);
    }
}

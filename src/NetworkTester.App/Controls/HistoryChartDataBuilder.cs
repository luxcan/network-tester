using NetworkTester.Engine.Monitoring;
using NetworkTester.Engine.Persistence;

namespace NetworkTester.App.Controls;

/// <summary>
/// Pure: a pair's monitoring history (PRP 14's <see cref="LinkHistory"/>) as <see cref="RttChartData"/> for Link detail
/// (U-10: p50 per minute or hour over the p5–p95 band, x in Unix seconds shown in local time). Every value is the
/// history's own; nothing is recomputed. A point gated by M-3 (fewer than 100 probes) has no band (G5) and a point without
/// echoes no p50: both leave a hole. Gaps carry their words (<see cref="GapLabels"/>); under-load minutes and spans are
/// shaded as under load; timeline notes become markers.
/// </summary>
public static class HistoryChartDataBuilder
{
    public const string BandLabel = "p5–p95";

    public static RttChartData FromHistory(LinkHistory history, IReadOnlyList<TimelineNote> notes, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(history);
        ArgumentNullException.ThrowIfNull(notes);
        var step = history.Resolution.TotalSeconds;
        var seconds = new List<double>();
        var p50 = new List<double>();
        var low = new List<double>();
        var high = new List<double>();
        var lost = new List<double>();
        var underLoad = new List<(double From, double To)>();
        foreach (var point in history.Points.OrderBy(p => p.AtUtc))
        {
            var x = UnixSeconds(point.AtUtc);
            seconds.Add(x);
            p50.Add(point.P50Ms ?? double.NaN);
            var banded = !point.TooFewSamples && point.P5Ms is not null && point.P95Ms is not null;
            low.Add(banded ? point.P5Ms!.Value : double.NaN);
            high.Add(banded ? point.P95Ms!.Value : double.NaN);
            if (point.Lost > 0)
            {
                lost.Add(x);
            }

            if (point.UnderLoad)
            {
                AddSpan(underLoad, x, x + step);
            }
        }

        var end = history.ToUtc < nowUtc ? history.ToUtc : nowUtc;
        var gaps = new List<RttChartGap>();
        foreach (var gap in history.Gaps)
        {
            var from = UnixSeconds(gap.StartUtc < history.FromUtc ? history.FromUtc : gap.StartUtc);
            var to = UnixSeconds(gap.EndUtc is { } closed && closed < end ? closed : end);
            if (to <= from)
            {
                continue;
            }

            if (gap.Kind == GapKind.UnderLoad)
            {
                AddSpan(underLoad, from, to);
            }
            else
            {
                gaps.Add(new RttChartGap(from, to, GapLabels.Text(gap, nowUtc), gap.Kind == GapKind.Outage));
            }
        }

        var markers = notes
            .Select(n => new RttChartNote(UnixSeconds(n.AtUtc), n.EndUtc is { } until ? UnixSeconds(until) : null, n.Text))
            .ToList();
        var start = UnixSeconds(history.FromUtc);
        return new RttChartData(seconds, p50, low, high, BandLabel, lost, underLoad, gaps,
            Math.Max(1, UnixSeconds(history.ToUtc) - start), XIsWallClock: true)
        {
            Notes = markers,
            AxisStartSeconds = start,
        };
    }

    /// <summary>Joins a span that starts where the last one ends.</summary>
    private static void AddSpan(List<(double From, double To)> spans, double from, double to)
    {
        if (spans.Count > 0 && spans[^1].To >= from)
        {
            spans[^1] = (spans[^1].From, Math.Max(spans[^1].To, to));
            return;
        }

        spans.Add((from, to));
    }

    private static double UnixSeconds(DateTimeOffset utc) => utc.ToUnixTimeMilliseconds() / 1000.0;
}

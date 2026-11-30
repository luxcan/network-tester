using NetworkTester.Domain.Latency;
using NetworkTester.Engine.Runs;

namespace NetworkTester.App.Controls;

/// <summary>
/// Pure: a run's per-second intervals (M-11) as <see cref="RttChartData"/>. Each point is an interval's own p50 and its
/// min / max band, never a derived percentile (percentiles are never averaged, G3). X is seconds from the run start,
/// from each interval's start time, so the latency phases of a Commission link share one axis; the under-load spans
/// are the runs of seconds the engine tagged with a load direction.
/// </summary>
public static class RttChartDataBuilder
{
    public const string RunBandLabel = "min–max";

    public static RttChartData FromRun(RunSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var seconds = new List<double>();
        var p50 = new List<double>();
        var low = new List<double>();
        var high = new List<double>();
        var lost = new List<double>();
        var underLoad = new List<(double From, double To)>();
        (double From, double To)? open = null;
        var lastSecond = int.MinValue;
        var lastX = 0.0;

        foreach (var interval in snapshot.RttSeconds.OrderBy(i => i.StartUtc))
        {
            var x = Math.Max(0, (interval.StartUtc - snapshot.StartedUtc).TotalSeconds);
            if (interval.P50Ms is { } median)
            {
                seconds.Add(x);
                p50.Add(median);
                low.Add(interval.MinMs ?? median);
                high.Add(interval.MaxMs ?? median);
            }

            if (interval.Lost > 0)
            {
                lost.Add(x);
            }

            open = TrackUnderLoad(interval, x, lastSecond, open, underLoad);
            lastSecond = interval.Second;
            lastX = Math.Max(lastX, x + 1);
        }

        if (open is { } last)
        {
            underLoad.Add(last);
        }

        var total = Math.Max(Math.Max((snapshot.EstimatedTotal ?? TimeSpan.Zero).TotalSeconds, snapshot.Elapsed.TotalSeconds), lastX);
        return new RttChartData(seconds, p50, low, high, RunBandLabel, lost, underLoad, [], total, XIsWallClock: false);
    }

    /// <summary>Extends the open span with a loaded second that follows it, or closes it and maybe opens a new one.</summary>
    private static (double From, double To)? TrackUnderLoad(
        SecondInterval interval, double x, int lastSecond, (double From, double To)? open, List<(double From, double To)> spans)
    {
        if (interval.UnderLoad is null)
        {
            if (open is { } closed)
            {
                spans.Add(closed);
            }

            return null;
        }

        if (open is { } current && interval.Second == lastSecond + 1)
        {
            return (current.From, x + 1);
        }

        if (open is { } previous)
        {
            spans.Add(previous);
        }

        return (x, x + 1);
    }
}

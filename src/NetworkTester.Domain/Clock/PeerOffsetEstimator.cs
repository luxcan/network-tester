using NetworkTester.Domain.Statistics;

namespace NetworkTester.Domain.Clock;

/// <summary>
/// M-19 step 3, the NTP-style offset from the fastest echo probes: offset = ((T2 − T1) + (T3 − T4)) / 2 over the
/// fastest 10 % of each 10 s window (a lower envelope, PRP 12 G9), bound = ± the smallest RTT / 2, and a least-squares
/// drift fit once the kept probes span 60 s over at least 3 windows (the offset is then the fit's value at the last
/// kept probe). A path asymmetry biases the offset by half the asymmetry, within the bound: the cross-check can prove
/// a clock wrong, never right.
/// </summary>
public static class PeerOffsetEstimator
{
    private const double NsPerMs = 1e6;
    private const double PartsPerMillion = 1e6;
    private const double Median = 50;

    /// <summary>Null with fewer than 20 samples or fewer than 5 kept probes.</summary>
    public static PeerOffsetEstimate? Estimate(ReadOnlySpan<ClockOffsetSample> samples)
    {
        if (samples.Length < NetworkTesterDefaults.PeerOffsetMinSamples)
        {
            return null;
        }

        var originNs = long.MaxValue;
        foreach (var sample in samples)
        {
            originNs = Math.Min(originNs, sample.T1WallNs);
        }

        var windowNs = NetworkTesterDefaults.PeerOffsetWindow.Ticks * TimeSpan.NanosecondsPerTick;
        var windows = new SortedDictionary<long, List<(long T1, double OffsetNs, long RttNs)>>();
        foreach (var sample in samples)
        {
            var rttNs = (sample.T4WallNs - sample.T1WallNs) - (sample.T3WallNs - sample.T2WallNs);
            if (rttNs < 0)
            {
                continue;
            }

            var offsetNs = ((double)(sample.T2WallNs - sample.T1WallNs) + (sample.T3WallNs - sample.T4WallNs)) / 2;
            var window = (sample.T1WallNs - originNs) / windowNs;
            if (!windows.TryGetValue(window, out var list))
            {
                list = [];
                windows[window] = list;
            }

            list.Add((sample.T1WallNs, offsetNs, rttNs));
        }

        var kept = new List<(long T1, double OffsetNs, long RttNs)>();
        foreach (var list in windows.Values)
        {
            var take = Math.Max(1, (int)Math.Ceiling(list.Count * NetworkTesterDefaults.PeerOffsetFastestFraction));
            kept.AddRange(list.OrderBy(x => x.RttNs).Take(take));
        }

        if (kept.Count < NetworkTesterDefaults.PeerOffsetMinKept)
        {
            return null;
        }

        var boundNs = kept.Min(k => k.RttNs) / 2.0;
        var firstNs = kept.Min(k => k.T1);
        var lastNs = kept.Max(k => k.T1);
        var minSpanNs = NetworkTesterDefaults.PeerOffsetMinSpanForDrift.Ticks * TimeSpan.NanosecondsPerTick;
        double offset;
        double driftPpm;
        if (lastNs - firstNs >= minSpanNs && windows.Count >= NetworkTesterDefaults.PeerOffsetMinWindowsForDrift)
        {
            // Rebased on the last kept probe, so the intercept is the offset "now" and no large value enters the sums.
            var points = kept.Select(k => ((double)(k.T1 - lastNs), k.OffsetNs)).ToList();
            var (slope, intercept) = LinearFit.LeastSquares(points);
            offset = intercept;
            driftPpm = slope * PartsPerMillion;
        }
        else
        {
            var sorted = kept.Select(k => k.OffsetNs).Order().ToArray();
            offset = Percentiles.NearestRank(sorted, Median);
            driftPpm = 0;
        }

        return new PeerOffsetEstimate(offset / NsPerMs, boundNs / NsPerMs, driftPpm, kept.Count);
    }
}

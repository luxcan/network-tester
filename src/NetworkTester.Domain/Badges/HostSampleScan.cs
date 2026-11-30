using NetworkTester.Domain.HostMetrics;
using NetworkTester.Domain.Runs;

namespace NetworkTester.Domain.Badges;

/// <summary>
/// Host-sample questions both <see cref="TrustBadgeEvaluator"/> and the findings engine ask, so the badge and the
/// finding that restates it always agree on the same seconds.
/// </summary>
internal static class HostSampleScan
{
    /// <summary>One-second samples further apart than this are not consecutive (a missed sample in between).</summary>
    private static readonly long s_maxSampleGapTicks = (long)(1.5 * TimeSpan.TicksPerSecond);

    /// <summary>The samples that fall in a measuring span, in time order.</summary>
    public static IReadOnlyList<HostMetricsSample> Measuring(IReadOnlyList<HostMetricsSample> samples, IReadOnlyList<PhaseSpan> spans) =>
        [.. samples.Where(s => spans.Any(span => span.Contains(s.UtcTicks))).OrderBy(s => s.UtcTicks)];

    /// <summary>
    /// The highest-peaking stretch of at least <paramref name="minSeconds"/> consecutive one-second samples, all
    /// inside one measuring span, with the busiest core at or above <paramref name="thresholdPct"/>.
    /// </summary>
    public static CpuStretch? WorstCpuStretch(
        IReadOnlyList<HostMetricsSample> samples, IReadOnlyList<PhaseSpan> spans, int minSeconds, double thresholdPct)
    {
        CpuStretch? worst = null;
        foreach (var span in spans)
        {
            var run = 0;
            var peak = 0.0;
            long? previousTicks = null;
            foreach (var sample in samples.Where(s => span.Contains(s.UtcTicks)).OrderBy(s => s.UtcTicks))
            {
                // A missing second breaks the stretch: busy samples far apart are not consecutive seconds.
                if (sample.UtcTicks - previousTicks > s_maxSampleGapTicks)
                {
                    run = 0;
                }

                previousTicks = sample.UtcTicks;
                if (sample.BusiestCorePct >= thresholdPct)
                {
                    run++;
                    peak = run == 1 ? sample.BusiestCorePct : Math.Max(peak, sample.BusiestCorePct);
                    if (run >= minSeconds && (worst is null || peak > worst.PeakPct))
                    {
                        worst = new CpuStretch(peak, span);
                    }
                }
                else
                {
                    run = 0;
                }
            }
        }

        return worst;
    }

    /// <summary>The card's nominal speed on that side; 0 when unknown (no samples, or a virtual card reporting 0).</summary>
    public static long NicSpeedBps(IReadOnlyList<HostMetricsSample> samples) =>
        samples.Count == 0 ? 0 : Math.Max(0, samples.Max(s => s.NicSpeedBps));
}

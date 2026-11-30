using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Statistics;

namespace NetworkTester.Domain.Latency;

/// <summary>TCP connect time statistics and failures by kind (M-12).</summary>
public static class ConnectTimeAnalyzer
{
    private const double Median = 50;
    private const double P95 = 95;

    /// <summary>M-12: an attempt lasting at least the initial RTO had its SYN retransmitted.</summary>
    public static bool IsSynRetransmitted(long durationNs, TimeSpan initialRto)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(durationNs);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(initialRto, TimeSpan.Zero);
        return durationNs >= initialRto.Ticks * TimeSpan.NanosecondsPerTick;
    }

    /// <summary>M-12: min / p50 / p95 (gated) / max over connected, not SYN-retransmitted attempts.</summary>
    public static ConnectTimeSummary Analyze(ReadOnlySpan<ConnectAttempt> attempts)
    {
        int completed = 0, refused = 0, timedOut = 0, reset = 0, synRetransmitted = 0;
        var durations = new List<double>();
        foreach (var attempt in attempts)
        {
            switch (attempt.Outcome)
            {
                case ConnectOutcome.Connected:
                    completed++;
                    if (attempt.SynRetransmitted)
                    {
                        synRetransmitted++;
                    }
                    else if (attempt.DurationNs is { } ns)
                    {
                        durations.Add(Nanoseconds.ToMs(ns));
                    }

                    break;
                case ConnectOutcome.Refused:
                    refused++;
                    break;
                case ConnectOutcome.TimedOut:
                    timedOut++;
                    break;
                case ConnectOutcome.Reset:
                    reset++;
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(attempts), attempt.Outcome, "Unknown connect outcome.");
            }
        }

        var sorted = durations.ToArray();
        Array.Sort(sorted);
        var any = sorted.Length > 0;
        return new ConnectTimeSummary(
            attempts.Length,
            completed,
            any ? sorted[0] : null,
            any ? Percentiles.NearestRank(sorted, Median) : null,
            Percentiles.Gated(sorted, P95),
            any ? sorted[^1] : null,
            refused,
            timedOut,
            reset,
            synRetransmitted);
    }
}

using NetworkTester.Domain.Statistics;

namespace NetworkTester.Domain.Latency;

/// <summary>
/// RTT jitter headline (M-6): mean of J over the run and the worst second, plus mean |IPDV| and the signed IPDV
/// p1/p99 (RFC 5481, gated like p99). All null with fewer than two values.
/// </summary>
public sealed record JitterSummary(
    double? MeanMs,
    double? WorstSecondMs,
    double? MeanAbsIpdvMs,
    PercentileValue IpdvP1Ms,
    PercentileValue IpdvP99Ms,
    int Pairs);

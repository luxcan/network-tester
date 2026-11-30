using NetworkTester.Domain.Statistics;

namespace NetworkTester.Domain.Latency;

/// <summary>
/// Network RTT statistics of one size class (M-1, M-2.1, M-3, M-7), ms. p95, p99 and PDV are gated; min, p50, avg
/// and max need one sample. <see cref="RawAvgMs"/> is the mean of t4 − t1 (a slow responder shows as raw − network).
/// </summary>
public sealed record RttStats(
    double? MinMs,
    double? P50Ms,
    double? AvgMs,
    PercentileValue P95Ms,
    PercentileValue P99Ms,
    double? MaxMs,
    PercentileValue PdvMs,
    int Count,
    double? RawAvgMs);

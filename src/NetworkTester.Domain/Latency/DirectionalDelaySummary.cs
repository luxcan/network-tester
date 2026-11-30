using NetworkTester.Domain.Statistics;

namespace NetworkTester.Domain.Latency;

/// <summary>
/// Per-direction delay variation and jitter without clock sync (M-8), all in ms. Forward = initiator → responder.
/// A largest rise is set only when it reaches <see cref="DirectionalDelayAnalyzer.RiseReportMs"/>.
/// </summary>
public sealed record DirectionalDelaySummary(
    double? ForwardJitterMs,
    PercentileValue ForwardVariationP50Ms,
    PercentileValue ForwardVariationP95Ms,
    double? ForwardLargestRiseMs,
    DateTimeOffset? ForwardLargestRiseAtUtc,
    double? ReverseJitterMs,
    PercentileValue ReverseVariationP50Ms,
    PercentileValue ReverseVariationP95Ms,
    double? ReverseLargestRiseMs,
    DateTimeOffset? ReverseLargestRiseAtUtc,
    int Segments);

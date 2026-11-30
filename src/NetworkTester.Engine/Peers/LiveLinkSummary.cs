namespace NetworkTester.Engine.Peers;

/// <summary>The Devices row's live figures (shape only here; PRP 14 fills it from monitoring and the last throughput run).</summary>
public sealed record LiveLinkSummary(
    double? RttP50Ms,
    double? LossPercent,
    long Lost,
    long Sent,
    double? JitterMs,
    double? LastForwardMbps,
    double? LastReverseMbps,
    DateTimeOffset? LastThroughputUtc,
    DateTimeOffset AsOfUtc,
    bool IsStale,
    string MeasuredByDevice);

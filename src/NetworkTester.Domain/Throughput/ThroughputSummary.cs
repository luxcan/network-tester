namespace NetworkTester.Domain.Throughput;

/// <summary>Throughput per direction (M-13); a direction that did not run is null. Forward = initiator → responder.</summary>
public sealed record ThroughputSummary(DirectionThroughput? Forward, DirectionThroughput? Reverse);

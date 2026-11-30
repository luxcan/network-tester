namespace NetworkTester.Domain.HostMetrics;

/// <summary>
/// <c>RunSummary.Host</c> (PRP 13): this device and, when the peer sent its samples (<c>host-metrics-v1</c>), the peer.
/// </summary>
public sealed record HostMetricsSummary(HostSideSummary Local, HostSideSummary? Peer);

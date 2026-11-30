namespace NetworkTester.Protocol.Messages;

/// <summary>
/// One second's record, sent by both sides (protocol.md P-4.1). The responder puts a <see cref="ClockAnchor"/> in
/// every one for the peer clock cross-check (measurement.md M-19, PRP 12).
/// </summary>
public sealed record ProgressBody(
    int Second,
    ResponderCountsDto? Responder = null,
    HostMetricsDto? Host = null,
    ProgressThroughputDto? Throughput = null,
    ProgressMtuDto? Mtu = null,
    ClockAnchorDto? ClockAnchor = null);

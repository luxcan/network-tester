namespace NetworkTester.Protocol.Messages;

/// <summary>
/// <c>Progress.clockAnchor</c> (measurement.md M-19): the sender's wall clock (ns since 1970-01-01 UTC) and its own
/// monotonic clock (ns), read at the same instant.
/// </summary>
public sealed record ClockAnchorDto(long WallUtcNs, long MonotonicNs);

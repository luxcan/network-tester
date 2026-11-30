using NetworkTester.Domain.Clock;

namespace NetworkTester.Protocol.Messages;

/// <summary>
/// A device's clock status (protocol.md P-4.1). The <c>Own*</c> members carry the sender's own SNTP check, so the
/// peer cross-check can compare both devices' offsets (measurement.md M-19, PRP 12).
/// </summary>
public sealed record ClockStatusDto(
    ClockStatusKind Kind,
    double? BoundMs = null,
    string? Reason = null,
    double? OwnOffsetMs = null,
    double? OwnBoundMs = null,
    DateTimeOffset? OwnCheckedUtc = null);

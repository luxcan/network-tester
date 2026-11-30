using NetworkTester.Domain.Clock;
using NetworkTester.Protocol.Messages;

namespace NetworkTester.Engine.Clock;

/// <summary>
/// <see cref="ClockStatus"/> ↔ <see cref="ClockStatusDto"/> (protocol.md P-4.1). A peer's frame is hostile: a negative
/// bound, an incomplete own check or an offset beyond a day leaves the part out rather than trusting it.
/// </summary>
internal static class ClockStatusMapper
{
    private static readonly double s_maxOffsetMs = TimeSpan.FromDays(1).TotalMilliseconds;

    public static ClockStatusDto ToDto(ClockStatus status)
    {
        ArgumentNullException.ThrowIfNull(status);
        var own = status.OwnCheck;
        return new ClockStatusDto(status.Kind, status.BoundMs, status.Reason, own?.OffsetMs, own?.BoundMs, own?.AtUtc);
    }

    /// <summary>The status a peer reported, its own check labelled with the peer's name (the wire does not carry its server).</summary>
    public static ClockStatus FromDto(ClockStatusDto? dto, string peerName)
    {
        if (dto is null)
        {
            return ClockStatus.Unknown;
        }

        var bound = dto.BoundMs is >= 0 and <= double.MaxValue ? dto.BoundMs : null;
        return new ClockStatus(dto.Kind, bound, dto.Reason) { OwnCheck = OwnCheckOf(dto, peerName) };
    }

    public static SntpMeasurement? OwnCheckOf(ClockStatusDto? dto, string peerName)
    {
        if (dto is not { OwnOffsetMs: { } offset, OwnBoundMs: { } bound, OwnCheckedUtc: { } at }
            || !double.IsFinite(offset) || Math.Abs(offset) > s_maxOffsetMs || !double.IsFinite(bound) || bound < 0)
        {
            return null;
        }

        return new SntpMeasurement(peerName, offset, bound, at.ToUniversalTime());
    }
}

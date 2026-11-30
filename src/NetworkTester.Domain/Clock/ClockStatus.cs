using NetworkTester.Domain.Badges;

namespace NetworkTester.Domain.Clock;

/// <summary>
/// A device's clock state (M-19), built by <see cref="ClockStatusEvaluator"/>. <see cref="Reason"/> explains anything but
/// Synced; <see cref="OwnCheck"/> is the device's own SNTP check, which travels with the status (ClockStatusDto.own*).
/// </summary>
public sealed record ClockStatus(ClockStatusKind Kind, double? BoundMs, string? Reason)
{
    private const char PlusMinus = '±';

    public static ClockStatus Unknown { get; } = new(ClockStatusKind.Unknown, null, null);

    /// <summary>The own SNTP check behind this status, if any (PRP 12).</summary>
    public SntpMeasurement? OwnCheck { get; init; }

    /// <summary>"Synced ±1.2 ms", "Unverified", "Out of sync", "Unknown".</summary>
    public string DisplayText => Kind switch
    {
        ClockStatusKind.Synced => BoundMs is null ? "Synced" : "Synced " + Bound(),
        ClockStatusKind.Unverified => "Unverified",
        ClockStatusKind.OutOfSync => "Out of sync",
        _ => "Unknown",
    };

    /// <summary>Devices table Clock column: "±1.2 ms", "Unverified", "Out of sync", "—".</summary>
    public string ShortText => Kind switch
    {
        ClockStatusKind.Synced => BoundMs is null ? "Synced" : Bound(),
        ClockStatusKind.Unverified => "Unverified",
        ClockStatusKind.OutOfSync => "Out of sync",
        _ => Formatting.DisplayText.Dash,
    };

    /// <summary>Status strip: "Clock: synced ±0.8 ms", "Clock: unverified", "Clock: out of sync", "Clock: not checked yet".</summary>
    public string StripText => Kind switch
    {
        ClockStatusKind.Synced => BoundMs is null ? "Clock: synced" : "Clock: synced " + Bound(),
        ClockStatusKind.Unverified => "Clock: unverified",
        ClockStatusKind.OutOfSync => "Clock: out of sync",
        _ => "Clock: not checked yet",
    };

    /// <summary>Synced green, out of sync red, unverified and unknown amber.</summary>
    public Level Level => Kind switch
    {
        ClockStatusKind.Synced => Level.Green,
        ClockStatusKind.OutOfSync => Level.Red,
        _ => Level.Amber,
    };

    private string Bound() => PlusMinus + Formatting.DisplayText.Ms(BoundMs!.Value);
}

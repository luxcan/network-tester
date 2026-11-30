using NetworkTester.Domain.Clock;

namespace NetworkTester.Engine.Clock;

/// <summary>
/// Settings &gt; Clock (PRP 20): the status, Windows' view, the app's own check (or why it failed), the server checked
/// and whether it came from Windows or the override, the peer cross-check line and when the last check ran.
/// </summary>
public sealed record ClockCheckDetails(
    ClockStatus Status,
    WindowsTimeStatus Windows,
    SntpMeasurement? OwnCheck,
    string? OwnCheckFailureText,
    string TimeServer,
    bool TimeServerFromWindows,
    CrossCheckOutcome CrossCheck,
    DateTimeOffset? CheckedUtc)
{
    public static ClockCheckDetails NotChecked { get; } = new(ClockStatus.Unknown, WindowsTimeStatus.Unknown, null, null, string.Empty, true, CrossCheckOutcome.None, null);
}

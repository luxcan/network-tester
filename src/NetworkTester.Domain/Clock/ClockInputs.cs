namespace NetworkTester.Domain.Clock;

/// <summary>
/// Everything <see cref="ClockStatusEvaluator.Evaluate"/> combines: Windows' view, the own SNTP check (or why it
/// failed), the cross-check, a time step not yet followed by a good check, the names for the texts, and the zone the
/// step's time of day is written in.
/// </summary>
public sealed record ClockInputs(
    WindowsTimeStatus Windows,
    SntpMeasurement? OwnCheck,
    string? OwnCheckFailure,
    CrossCheckOutcome? CrossCheck,
    TimeStep? UnresolvedStep,
    string LocalName,
    string TimeServer,
    DateTimeOffset NowUtc)
{
    public TimeZoneInfo TimeZone { get; init; } = TimeZoneInfo.Utc;
}

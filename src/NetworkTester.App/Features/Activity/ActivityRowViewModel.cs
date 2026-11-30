using NetworkTester.Domain.Activity;
using NetworkTester.Domain.Formatting;
using NetworkTester.Domain.Runs;

namespace NetworkTester.App.Features.Activity;

/// <summary>
/// One Activity row (Activity.dc.html): the writer's texts as stored, the time in the table format ("Today 09:12"), the
/// volume as <see cref="DisplayText.VolumeExact"/> ("1.0 GB"), missing values "—" (drawn in <c>TextDisabled</c>), and the
/// outcome's tone copied from the entry. A row with a run id is a link to Run detail.
/// </summary>
public sealed record ActivityRowViewModel(string Time, string Event, RunId? RunId, string Devices, string StartedBy,
    string Granted, string Volume, string Outcome, OutcomeTone Tone)
{
    public bool IsRunLink => RunId is not null;

    public bool IsDevicesMissing => Devices == DisplayText.Dash;

    public bool IsStartedByMissing => StartedBy == DisplayText.Dash;

    public bool IsGrantedMissing => Granted == DisplayText.Dash;

    public bool IsVolumeMissing => Volume == DisplayText.Dash;

    public static ActivityRowViewModel From(ActivityEntry entry, DateTimeOffset nowUtc, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return new ActivityRowViewModel(
            DisplayText.WallTime(entry.Utc, nowUtc, zone),
            entry.EventText,
            entry.RunId,
            OrDash(entry.DevicesText),
            OrDash(entry.StartedByText),
            OrDash(entry.GrantedText),
            entry.VolumeBytes is { } bytes ? DisplayText.VolumeExact(bytes) : DisplayText.Dash,
            OrDash(entry.OutcomeText),
            entry.OutcomeTone);
    }

    private static string OrDash(string? text) => string.IsNullOrWhiteSpace(text) ? DisplayText.Dash : text;
}

using NetworkTester.Domain.Activity;
using NetworkTester.Domain.Badges;
using NetworkTester.Domain.Runs;

namespace NetworkTester.App.Features.LinkDetail;

/// <summary>
/// One row of Link detail's Runs table, straight from the stored <see cref="RunListItem"/> (LinkDetail.dc.html): Started,
/// Profile, Summary, Trust (coloured by its level), Started by, Outcome (plain when completed, amber when stopped, red when
/// failed — the mockup's colours, as an <see cref="OutcomeTone"/>) and Open.
/// </summary>
public sealed record RunRowViewModel(RunId Id, string Started, string Profile, string Summary, string Trust, Level TrustLevel,
    string StartedBy, string Outcome, OutcomeTone OutcomeTone)
{
    public static RunRowViewModel From(RunListItem item, DateTimeOffset nowUtc, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new RunRowViewModel(
            item.RunId,
            Domain.Formatting.DisplayText.WallTime(item.StartedUtc, nowUtc, zone),
            item.ProfileText,
            item.SummaryText,
            item.TrustText,
            item.TrustLevel,
            item.StartedByText,
            item.OutcomeText,
            item.OutcomeLevel switch
            {
                Level.Green => OutcomeTone.Normal,
                Level.Amber => OutcomeTone.Warn,
                _ => OutcomeTone.Error,
            });
    }
}

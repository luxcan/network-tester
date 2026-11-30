using NetworkTester.Domain.Formatting;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Engine.Runs;

namespace NetworkTester.App.Features.RunDetail;

/// <summary>
/// The run texts Run detail and the status strip share, from <see cref="DisplayText"/> pieces only: the elapsed-of-total
/// clock ("1:18 of about 1:45": "about" for Quick check and Commission link, § 8 Q12) and "finished 09:14".
/// </summary>
internal static class RunDetailText
{
    public static bool IsRunning(RunOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        return outcome.State is RunState.Running or RunState.Pending;
    }

    public static bool IsApproximate(ProfileKind profile) => profile is ProfileKind.QuickCheck or ProfileKind.CommissionLink;

    /// <summary>"1:18 of about 1:45", "0:24:10 of 1:00:00" while running; "finished 09:14" once ended.</summary>
    public static string Clock(RunSnapshot snapshot, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(zone);
        return IsRunning(snapshot.Outcome)
            ? DisplayText.Clock(snapshot.Elapsed, snapshot.EstimatedTotal, IsApproximate(snapshot.Profile))
            : "finished " + DisplayText.TimeOfDay(snapshot.StartedUtc + snapshot.Elapsed, zone);
    }

    /// <summary>The status strip's running-run link: "Latency · Branch-02 · 0:42:10 of 1:00:00".</summary>
    public static string RunningLink(RunSnapshot snapshot, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return RunListItem.ProfileName(snapshot.Profile) + " · " + snapshot.PeerName + " · " + Clock(snapshot, zone);
    }
}

using NetworkTester.Domain.Badges;
using NetworkTester.Domain.Formatting;
using NetworkTester.Engine.Platform;

namespace NetworkTester.Engine.Maintenance;

/// <summary>The result lines of "Remove from this PC" (PRP 20 § 5), in order, each only when it applies: the ONE place they are worded.</summary>
internal static class RemoveReportText
{
    public const string Confirmation =
        "This deletes every Windows Firewall rule whose program is this NetworkTester.exe, including the ones Windows created "
        + "from its own prompt. Windows asks for administrator approval once. The data in this folder (data\\networktester.db "
        + "and identity.key) is not touched, and nothing is added.";

    public const string NoneFound = "No Windows Firewall rules pointed at this NetworkTester.exe.";
    public const string Cancelled = "Administrator approval was not given, so nothing was removed.";
    public const string TemporaryKey = "The app's temporary key in this user's key store is deleted when the app closes.";
    public const string Final = "Nothing of Network Tester remains outside this folder. Close the app, then delete the folder.";

    public static RemoveFromPcResult Build(RemovalReport report, FirewallStatus status)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(status);
        var lines = new List<string>();
        if (report.Removed > 0)
        {
            lines.Add(Removed(report.Removed));
        }

        if (report.FoundBefore == 0 && report.Error is null)
        {
            lines.Add(NoneFound);
        }

        if (!status.IsWindowsFirewall && status.ManagedBy is not (FirewallStatus.UnknownName or FirewallStatus.NoFirewallName))
        {
            lines.Add(ThirdParty(status.ManagedBy));
        }

        if (report.Cancelled)
        {
            lines.Add(Cancelled);
            return new RemoveFromPcResult(false, true, Level.Amber, lines, false);
        }

        if (report.Error is { } error)
        {
            lines.Add("The rules could not be removed: " + error);
            return new RemoveFromPcResult(false, false, Level.Red, lines, false);
        }

        if (report.RemainingAfter > 0)
        {
            lines.Add(Remaining(report.RemainingAfter, report.RemainingNames));
            return new RemoveFromPcResult(false, false, Level.Red, lines, false);
        }

        lines.Add(TemporaryKey);
        lines.Add(Final);
        return new RemoveFromPcResult(true, false, Level.Green, lines, true);
    }

    /// <summary>"Removed 2 Windows Firewall rules that pointed at this NetworkTester.exe." (1 → "rule").</summary>
    public static string Removed(int count) =>
        "Removed " + (count == 1 ? "1 Windows Firewall rule" : DisplayText.Count(count) + " Windows Firewall rules") + " that pointed at this NetworkTester.exe.";

    /// <summary>"Symantec Endpoint Protection manages the firewall on this PC. Network Tester added nothing there; …"</summary>
    public static string ThirdParty(string product) =>
        product + " manages the firewall on this PC. Network Tester added nothing there; any entry for it in IT's policy is IT's to remove.";

    /// <summary>"2 rules could not be removed: A, B. Remove them in Windows Defender Firewall (Advanced settings › Inbound Rules)."</summary>
    public static string Remaining(int count, IReadOnlyList<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        var subject = count == 1 ? "1 rule could not be removed" : DisplayText.Count(count) + " rules could not be removed";
        var named = names.Count > 0 ? ": " + string.Join(", ", names) : string.Empty;
        return subject + named + ". Remove them in Windows Defender Firewall (Advanced settings › Inbound Rules).";
    }
}

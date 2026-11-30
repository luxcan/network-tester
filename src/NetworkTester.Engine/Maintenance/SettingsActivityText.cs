using System.Globalization;
using NetworkTester.Domain.Activity;
using NetworkTester.Domain.Formatting;
using NetworkTester.Domain.Limits;
using NetworkTester.Engine.Platform;

namespace NetworkTester.Engine.Maintenance;

/// <summary>
/// The Activity rows of Settings (Activity.dc.html: "Limits changed · HQ · a.lee · Heavy tests per hour 4 → 6 · Saved")
/// and of "Remove from this PC": the ONE place their texts live.
/// </summary>
internal static class SettingsActivityText
{
    public const string LimitsChangedEvent = "Limits changed";
    public const string SettingsChangedEvent = "Settings changed";
    public const string RemoveFromPcEvent = "Remove from this PC";
    public const string Saved = "Saved";
    public const string LinkSpeedText = "link speed";
    public const string FromWindowsText = "from Windows";
    public const string AllInterfacesText = "all interfaces";
    public const string NoneText = "none";

    private const string Arrow = " → ";
    private const string Separator = " · ";

    /// <summary>One line per changed limit, in the card's order.</summary>
    public static IReadOnlyList<string> LimitLines(DeviceLimits before, DeviceLimits after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        var lines = new List<string>();
        Add(lines, "Max throughput rate", Throughput(before.MaxThroughputMbps), Throughput(after.MaxThroughputMbps));
        Add(lines, "Max duration per direction", DisplayText.Duration(before.MaxDurationPerDirection), DisplayText.Duration(after.MaxDurationPerDirection));
        Add(lines, "Max streams", Number(before.MaxStreams), Number(after.MaxStreams));
        Add(lines, "Heavy tests per hour", Number(before.MaxHeavyTestsPerHour), Number(after.MaxHeavyTestsPerHour));
        return lines;
    }

    /// <summary>"Device name HQ-PC01 → HQ", "Control port 47200 → 47300", … for every changed This device (and Clock) field.</summary>
    public static IReadOnlyList<string> DeviceLines(SavedValues before, SavedValues after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        var lines = new List<string>();
        Add(lines, "Device name", before.Name, after.Name);
        Add(lines, "Address", OrNone(before.AdvertisedAddress), OrNone(after.AdvertisedAddress));
        Add(lines, "Interface", before.InterfaceAddress ?? AllInterfacesText, after.InterfaceAddress ?? AllInterfacesText);
        Add(lines, "Control port", Number(before.ControlPort), Number(after.ControlPort));
        Add(lines, "Data port", Number(before.DataPort), Number(after.DataPort));
        Add(lines, "Time server", before.TimeServer ?? FromWindowsText, after.TimeServer ?? FromWindowsText);
        return lines;
    }

    public static ActivityEntry LimitsChanged(string localName, string savedBy, string line, DateTimeOffset nowUtc) =>
        new(0, nowUtc, ActivityKind.LimitsChanged, LimitsChangedEvent, localName, savedBy, line, null, Saved, OutcomeTone.Normal, null, null);

    public static ActivityEntry SettingsChanged(string localName, string savedBy, IReadOnlyList<string> lines, DateTimeOffset nowUtc) =>
        new(0, nowUtc, ActivityKind.SettingsChanged, SettingsChangedEvent, localName, savedBy, string.Join(Separator, lines), null, Saved, OutcomeTone.Normal, null, null);

    /// <summary>Granted "Deleted 2 firewall rules"; outcome "Nothing remains outside the folder" / "Cancelled" / "2 rules remain".</summary>
    public static ActivityEntry RemoveFromPc(string localName, string requestedBy, RemovalReport report, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(report);
        var granted = report.Cancelled ? "Nothing deleted" : "Deleted " + Rules(report.Removed);
        var (outcome, tone) = report switch
        {
            { Cancelled: true } => ("Cancelled", OutcomeTone.Warn),
            { Error: { } error } => ("Could not run: " + error, OutcomeTone.Error),
            { RemainingAfter: 1 } => ("1 rule remains", OutcomeTone.Error),
            { RemainingAfter: > 1 } => (DisplayText.Count(report.RemainingAfter) + " rules remain", OutcomeTone.Error),
            _ => ("Nothing remains outside the folder", OutcomeTone.Normal),
        };
        return new ActivityEntry(0, nowUtc, ActivityKind.RemoveFromPc, RemoveFromPcEvent, localName, requestedBy, granted, null, outcome, tone, null, null);
    }

    private static string Rules(int count) => count == 1 ? "1 firewall rule" : DisplayText.Count(count) + " firewall rules";

    private static void Add(List<string> lines, string label, string before, string after)
    {
        if (!string.Equals(before, after, StringComparison.Ordinal))
        {
            lines.Add(label + " " + before + Arrow + after);
        }
    }

    private static string Throughput(int? mbps) => mbps is { } value ? DisplayText.Mbps(value) : LinkSpeedText;

    private static string OrNone(string? text) => string.IsNullOrWhiteSpace(text) ? NoneText : text;

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
}

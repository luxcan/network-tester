using NetworkTester.Tests.Shared;

namespace NetworkTester.App.Tests.Scanning;

/// <summary>
/// The static wording of FirstLaunch.dc.html and PairModal.dc.html (PRP 16 § 5 tables) appears verbatim in the view or its
/// view model: a paraphrase fails here, because a binding to the wrong string fails nowhere else.
/// </summary>
public sealed class MockupWordingTests
{
    private static readonly string[] s_pairStrings =
    [
        "Pair device", "Show a code", "Enter a code",
        "Use this when the other person will type a code on their device. Pairing is off until you press the button, and stays on for 10 minutes.",
        "Read the address and the code to the person at the other device. They press ", "Pair device › Enter a code", " and type both.",
        "\"Address\"", "\"Code\"", "\"Expires\"", " · works once", "Waiting for the other device…", ") is pairing…", " is pairing…",
        "Listening on ports ", "A wrong code was tried from ", " left. After ", ", pairing closes.",
        "The code expired before anyone used it. Press New code to show another.",
        "Pairing closed after 5 wrong codes. Press Show a code to start again.",
        "Could not copy: another program is using the clipboard. Try again.",
        "Use this when the other device is showing a code. Type what the other person reads to you.",
        "Address of the other device (name or IP; add :port if not ", "8-digit code from the other device",
        "e.g. branch05.example.lan", "e.g. 4829 1375",
        "Only one device can pair with this code.", "Enter the address and the 8-digit code", "\"Contacting \"",
        "Copy address and code", "New code", "Stop pairing", "\"Cancel\"", "\"Stop\"", "\"Pair\"", "\"Done\"", "Run Quick check",
        "Paired with ", " · v", "Its fingerprint", "(should match the one on ", "'s screen)", "Who can start tests",
        " now appears on Devices.", "This link goes through NAT.",
    ];

    private static readonly string[] s_devicesStrings =
    [
        "This device: ", " · listening on ", " · not listening: ", "Change in Settings", "No devices paired yet",
        "Pairing takes two people, one at each device, usually on a phone call. One person shows a code, the other enters it.",
        "Show a code", "Enter a code", "Tests are chosen later, when you press Run test on a paired device.", "Pair device",
    ];

    private static readonly string[] s_runTestStrings =
    [
        "What will run", "Duration", "recommended 1 minute · up to 24 hours", "\"Rate\"", "Mbit/s", "Each direction for",
        "recommended 10 seconds · up to 1 hour", "\"Load\"", "Data sent", "\"Cancel\"", "\"Start\"", "Run test · ",
        "Quick check", "Connect time and latency. No load on the link.", "about 30 s",
        "Full UDP echo: RTT, loss by direction, jitter. You choose how long.", "1 min to 24 h",
        "TCP, one direction after the other. You choose rate and time.", "10 s to 1 h each way · loads link",
        "Commission link", "Everything, plus latency while loaded. You choose rate and times.", "about 2 min by default · loads link",
        "Run for", "Latency part for", "the idle latency part, before the load",
        "no load on the link · about 0.1 Mbit/s each way · keep the app open at both ends", "\"minutes\"", "\"hours\"", "\"seconds\"",
    ];

    private static readonly string[] s_runDetailStrings =
    [
        "Phases", "Findings", "Your notes", "\"Label\"", "\"Notes\"", "Save notes", "Round-trip time, per second", "\"p50\"", "min–max",
        "lost probe", "under load", "● LIVE", "RTT p50 / p95 / p99", "Loss · longest gap", "Jitter (mean / worst second)",
        "Throughput, per second", "\"Stream\"", "Retransmits", "TCP RTT", "Both devices, per second", "so you can tell a busy PC from a busy link",
        "Only the label and notes can change. Measured values never do.", "\"Stop\"", "Copy summary", "Export CSV", "Run again",
        "CPU total · busiest core", "Network Tester's own CPU", "Network card · now in / out", "Other traffic on the PC", "Card errors · discards",
        "UDP receive drops · TCP retransmits", "\"Connection\"", " (this device)", "rate ", "now: ", "result: ", "finished ",
    ];

    private static readonly string[] s_linkDetailStrings =
    [
        "\"1 h\"", "\"24 h\"", "\"7 d\"", "\"30 d\"", "Custom…", "Time range", "Edit device", "Export CSV", "Copy summary", "Run test",
        "RTT p50 · ", "last hour", "last 24 hours", "last 7 days", "last 30 days", "\"Loss\"", "RTT jitter", "Delay spread ",
        "Delay variation by direction", "Last throughput", "No throughput test yet", "Round-trip time, ", "p50 per minute", "p50 per hour",
        "under load (excluded from baseline)", "Add note…", "\"Runs\"", "\"Started\"", "\"Profile\"", "\"Summary\"", "\"Trust\"",
        "\"Started by\"", "\"Outcome\"", "\"Open\"", "Continuous monitoring is off for ", ". Turn it on in Edit device.",
        "Monitoring for this pair runs from ", ", so its history is kept there.", "No monitoring data in this range.", "No runs in this range.",
        "Too few samples for p99", "Custom range", "\"From\"", "\"To\"", "\"Show\"", "Timeline note", "Until (optional)", "\"Note\"",
        "Save note", "The start must be before the end.", "History goes back 2 years.", "Enter a date and time like 2026-11-28 09:00.",
        "Enter a note of up to 500 characters.",
    ];

    private static readonly string[] s_activityStrings =
    [
        "\"Device\"", "\"Kind\"", "\"When\"", "All devices", "All events", "\"Tests\"", "\"App closed\"", "\"Refused connections\"",
        "\"Limits changed\"", "\"Paired\"", "\"Revoked\"", "\"Identity changed\"", "\"Address changed\"", "\"Settings changed\"",
        "\"Find MTU\"", "\"Self-test\"", "\"Remove from this PC\"", "Last 24 hours", "Last 7 days", "Last 30 days", "Last 180 days",
        "Export CSV", "\"Time\"", "\"Event\"", "\"Devices\"", "\"Started by\"", "\"Granted\"", "\"Volume\"", "\"Outcome\"",
        "No events match these filters.", "Showing the latest ", " events. Narrow the filters to see older ones.",
    ];

    private static readonly string[] s_exportStrings =
    [
        "Exported ", " rows to ", "Change folder…", "Summary copied to the clipboard.", "Could not write to ", ". Choose another folder.",
        "Could not copy: another app is using the clipboard. Try again.", "Exporting…",
    ];

    [Fact]
    public void LinkDetailActivityAndExport_ContainMockupStrings()
    {
        var linkDetail = string.Concat(Directory.GetFiles(Path.Combine(RepositoryRootLocator.Path, "src", "NetworkTester.App", "Features", "LinkDetail"))
            .Select(File.ReadAllText)) + Read("Shell/ViewTemplates.xaml");
        var activity = Read("Features/Activity/ActivityView.xaml") + Read("Features/Activity/ActivityViewModel.cs") + Read("Shell/ViewTemplates.xaml");
        var export = Read("Infrastructure/ExportFeedback.cs");

        s_linkDetailStrings.Where(s => !linkDetail.Contains(s, StringComparison.Ordinal)).Should().BeEmpty();
        s_activityStrings.Where(s => !activity.Contains(s, StringComparison.Ordinal)).Should().BeEmpty();
        s_exportStrings.Where(s => !export.Contains(s, StringComparison.Ordinal)).Should().BeEmpty();
    }

    [Fact]
    public void RunTestAndRunDetail_ContainMockupHeadings()
    {
        var runTest = Read("Features/RunTest/RunTestView.xaml") + Read("Features/RunTest/RunTestViewModel.cs");
        var runDetail = Read("Features/RunDetail/RunDetailView.xaml") + Read("Features/RunDetail/RunDetailViewModel.cs")
            + Read("Features/RunDetail/HostMetricRows.cs") + Read("Features/RunDetail/RunDetailText.cs") + Read("Shell/ViewTemplates.xaml");

        s_runTestStrings.Where(s => !runTest.Contains(s, StringComparison.Ordinal)).Should().BeEmpty();
        s_runDetailStrings.Where(s => !runDetail.Contains(s, StringComparison.Ordinal)).Should().BeEmpty();
    }

    [Fact]
    public void PairDeviceView_ContainsMockupStrings()
    {
        var text = Read("Features/Pairing/PairDeviceView.xaml") + Read("Features/Pairing/PairDeviceViewModel.cs");

        s_pairStrings.Where(s => !text.Contains(s, StringComparison.Ordinal)).Should().BeEmpty();
    }

    [Fact]
    public void DevicesView_ContainsMockupStrings()
    {
        var text = Read("Features/Devices/DevicesView.xaml") + Read("Features/Devices/DevicesViewModel.cs") + Read("Shell/ViewTemplates.xaml");

        s_devicesStrings.Where(s => !text.Contains(s, StringComparison.Ordinal)).Should().BeEmpty();
    }

    private static string Read(string relative) =>
        File.ReadAllText(Path.Combine(RepositoryRootLocator.Path, "src", "NetworkTester.App", relative));
}

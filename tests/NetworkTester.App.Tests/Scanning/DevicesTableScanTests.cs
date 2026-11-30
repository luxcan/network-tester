using System.Xml.Linq;
using NetworkTester.App.Tests.Support.Scanning;
using NetworkTester.Tests.Shared;

namespace NetworkTester.App.Tests.Scanning;

/// <summary>
/// The Devices table's columns (Main.dc.html, U-6) and the static wording of Main.dc.html and DeviceModal.dc.html (PRP 17
/// § 5) as text: a wrong header or width renders without complaint, so the XAML itself is the test.
/// </summary>
public sealed class DevicesTableScanTests
{
    private const string DevicesView = "src/NetworkTester.App/Features/Devices/DevicesView.xaml";

    private static readonly XNamespace s_presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";

    private static readonly string[] s_tableStrings =
    [
        "Devices paired with ", " devices", "1 device", " · measured from ", " · live values cover the last ", " minutes",
        "Click a name for its history. ↑ = ", " to the device, ↓ = the device to ",
        ". A hollow grey dot means the other device's app is closed, which never raises a link alert.",
        "\"Run test\"", "\" · \"", "\"Edit\"", ", open history",
        "address changed ", " (was ", "via NAT · tests run from ", "tests run from ", "older than ",
        "\"Up\"", "\"Degraded\"", "\"Unreachable\"", "\"Not running\"", "app closed since ", "\"Not heard yet\"", "\"Revoked\"",
    ];

    private static readonly string[] s_editStrings =
    [
        "Edit ", "\"Connection\"", "\"Address\"", "\"Name\"", "\"Paired\"", "\"Version\"", "\"Who can start tests\"",
        " (PC name ", ") · renamed on that device in its Settings", " · its PC name, renamed on that device in its Settings",
        " · fingerprint ", " · last resolved ", "Enter a name or IPv4 address, optionally :port.",
        "\"Tests and monitoring\"", "Link speed (optional)", "\"Mbit/s\"", "Run test suggests half of it (",
        ") and warns above that. Left blank, tests are capped at ", "Run test suggests half of the link speed and warns above that.",
        " Mbit/s, or leave it blank.", "Continuous monitoring (RTT, loss, jitter · ", " a month)", "Allow throughput tests from ",
        "Metered link (4G/5G backup): slower monitoring and stronger warnings",
        "Revoke ", " will refuse ", " from now on and stop its monitoring. Pairing again needs a new code.", " still trusts ",
        " still trust ", "; revoke it there too if needed.", "Type ", " to confirm", "Keep ", "Revoke…", "\"Cancel\"", "\"Save\"",
        " was revoked or removed meanwhile. Nothing was saved.",
    ];

    [Fact]
    public void DevicesView_HeadersMatchMockup()
    {
        var headers = Columns().Select(HeaderText).ToList();

        headers.Should().Equal("Name", "Address", "Version", "Reachable", "RTT p50", "Loss", "Jitter", "Last throughput (↑ / ↓)", "Clock", "Actions");
    }

    [Fact]
    public void DevicesView_ColumnStarWidths_MatchU6()
    {
        var widths = Columns().Select(column => (string?)column.Attribute("Width")).ToList();

        widths.Should().Equal("12*", "15*", "8*", "16*", "7*", "6*", "7*", "12*", "7*", "10*");
    }

    [Fact]
    public void DevicesView_NumericHeadersRightAligned_GridHeldAt1100()
    {
        var rightAligned = Columns()
            .Where(column => column.Descendants(s_presentation + "Setter")
                .Any(setter => (string?)setter.Attribute("Property") == "HorizontalContentAlignment" && (string?)setter.Attribute("Value") == "Right"))
            .Select(HeaderText)
            .ToList();
        var grid = XamlScanner.Load(DevicesView).Descendants(s_presentation + "DataGrid").Single();

        rightAligned.Should().Equal("RTT p50", "Loss", "Jitter");
        ((string?)grid.Attribute("MinWidth")).Should().Be("1100", "below 1100 px the table scrolls inside its card (G4)");
        ((string?)grid.Parent!.Attribute("VerticalScrollBarVisibility")).Should().Be("Disabled", "the grid keeps its own vertical scrolling (G3)");
    }

    [Fact]
    public void DevicesView_ContainsMockupStrings()
    {
        var text = Read("Features/Devices/DevicesView.xaml") + Read("Features/Devices/DevicesViewModel.cs")
            + Read("Features/Devices/DeviceRowViewModel.cs") + Read("Features/Devices/DeviceRowMapper.cs");

        s_tableStrings.Where(s => !text.Contains(s, StringComparison.Ordinal)).Should().BeEmpty();
    }

    [Fact]
    public void EditDeviceView_ContainsMockupStrings()
    {
        var text = Read("Features/EditDevice/EditDeviceView.xaml") + Read("Features/EditDevice/EditDeviceViewModel.cs");

        s_editStrings.Where(s => !text.Contains(s, StringComparison.Ordinal)).Should().BeEmpty();
    }

    private static List<XElement> Columns() =>
        [.. XamlScanner.Load(DevicesView).Descendants(s_presentation + "DataGridTemplateColumn")];

    private static string HeaderText(XElement column) =>
        (string?)column.Attribute("Header")
        ?? string.Concat(column.Element(s_presentation + "DataGridTemplateColumn.Header")!.Descendants(s_presentation + "Run")
            .Select(run => (string?)run.Attribute("Text")));

    private static string Read(string relative) =>
        File.ReadAllText(Path.Combine(RepositoryRootLocator.Path, "src", "NetworkTester.App", relative));
}

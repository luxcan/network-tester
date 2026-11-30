using Microsoft.Extensions.Logging.Abstractions;
using NetworkTester.Domain.Activity;
using NetworkTester.Domain.Badges;
using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Maintenance;
using NetworkTester.Engine.Platform;
using NetworkTester.Engine.Tests.Support.Fakes;
using NetworkTester.Platform.Windows.Firewall;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Maintenance;

public sealed class RemoveFromPcServiceTests : IDisposable
{
    private const string Final = "Nothing of Network Tester remains outside this folder. Close the app, then delete the folder.";

    private readonly SandboxFolder _sandbox = new();
    private readonly FakeFirewallRuleReader _reader = new();
    private readonly FakeFirewallRuleRemover _remover = new();
    private readonly FakeFirewallInfo _firewall = new() { Status = FakeFirewallInfo.Windows() };
    private readonly FakeActivityLog _activity = new();
    private readonly FakeDeviceStore _devices = new();
    private readonly AppPaths _paths;

    public RemoveFromPcServiceTests()
    {
        _paths = new AppPaths(_sandbox.AppDirectory);
        _devices.SaveLocalAsync(new LocalDevice(new DeviceId(Guid.NewGuid()), "HQ", "hq-pc01", "hq.example.lan", null, 47200, 47201), CancellationToken.None)
            .GetAwaiter().GetResult();
    }

    public void Dispose() => _sandbox.Dispose();

    [Fact]
    public async Task RemoveFromPcService_RulesRemoved_RemovedAndFinalLine()
    {
        _reader.Rules[_paths.ExecutablePath] = 2;
        _remover.Report = new RemovalReport(2, 0, [], false, true, null);

        var result = await Service().RemoveAsync("a.lee", CancellationToken.None);

        result.Lines[0].Should().Be("Removed 2 Windows Firewall rules that pointed at this NetworkTester.exe.");
        result.Lines[^1].Should().Be(Final);
        result.Succeeded.Should().BeTrue();
        result.ShowClose.Should().BeTrue();
        result.Level.Should().Be(Level.Green);
    }

    [Fact]
    public async Task RemoveFromPcService_OneRuleRemoved_SingularLine()
    {
        _reader.Rules[_paths.ExecutablePath] = 1;
        _remover.Report = new RemovalReport(1, 0, [], false, true, null);

        var result = await Service().RemoveAsync("a.lee", CancellationToken.None);

        result.Lines[0].Should().Be("Removed 1 Windows Firewall rule that pointed at this NetworkTester.exe.");
    }

    [Fact]
    public async Task RemoveFromPcService_NoRules_NoElevationAndFinalLine()
    {
        var result = await Service().RemoveAsync("a.lee", CancellationToken.None);

        _remover.Requests.Should().BeEmpty("no UAC prompt when there is nothing to delete");
        result.Lines[0].Should().Be("No Windows Firewall rules pointed at this NetworkTester.exe.");
        result.Lines[^1].Should().Be(Final);
        result.ShowClose.Should().BeTrue();
    }

    [Fact]
    public async Task RemoveFromPcService_UacCancelled_CancelledTextNoClose()
    {
        _reader.Rules[_paths.ExecutablePath] = 2;
        _remover.Report = new RemovalReport(2, 2, ["Network Tester", "Network Tester"], true, true, null);

        var result = await Service().RemoveAsync("a.lee", CancellationToken.None);

        result.Lines.Should().Equal("Administrator approval was not given, so nothing was removed.");
        result.Cancelled.Should().BeTrue();
        result.ShowClose.Should().BeFalse();
        result.Level.Should().Be(Level.Amber);
        _activity.Entries.Should().ContainSingle().Which.OutcomeText.Should().Be("Cancelled");
    }

    [Fact]
    public async Task RemoveFromPcService_RulesRemain_NamesThemAndNoFinalLine()
    {
        _reader.Rules[_paths.ExecutablePath] = 3;
        _remover.Report = new RemovalReport(3, 2, ["Network Tester TCP", "Network Tester UDP"], false, true, null);

        var result = await Service().RemoveAsync("a.lee", CancellationToken.None);

        result.Lines.Should().Equal(
            "Removed 1 Windows Firewall rule that pointed at this NetworkTester.exe.",
            "2 rules could not be removed: Network Tester TCP, Network Tester UDP. Remove them in Windows Defender Firewall (Advanced settings › Inbound Rules).");
        result.Level.Should().Be(Level.Red);
        result.ShowClose.Should().BeFalse();
        _activity.Entries.Should().ContainSingle().Which.OutcomeText.Should().Be("2 rules remain");
    }

    [Fact]
    public async Task RemoveFromPcService_ThirdPartyFirewall_AddsItsSentence()
    {
        _firewall.Status = FakeFirewallInfo.ThirdParty("Symantec Endpoint Protection");

        var result = await Service().RemoveAsync("a.lee", CancellationToken.None);

        result.Lines.Should().Contain(
            "Symantec Endpoint Protection manages the firewall on this PC. Network Tester added nothing there; any entry for it in IT's policy is IT's to remove.");
        result.Lines[^1].Should().Be(Final);
    }

    [Fact]
    public async Task RemoveFromPcService_Always_WritesOneActivityRow()
    {
        _reader.Rules[_paths.ExecutablePath] = 2;
        _remover.Report = new RemovalReport(2, 0, [], false, true, null);

        await Service().RemoveAsync("a.lee", CancellationToken.None);

        var row = _activity.Entries.Should().ContainSingle().Subject;
        row.Kind.Should().Be(ActivityKind.RemoveFromPc);
        row.EventText.Should().Be("Remove from this PC");
        row.DevicesText.Should().Be("HQ");
        row.StartedByText.Should().Be("a.lee");
        row.GrantedText.Should().Be("Deleted 2 firewall rules");
        row.OutcomeText.Should().Be("Nothing remains outside the folder");
    }

    [Fact]
    public async Task RemoveFromPcService_RulesForOtherPrograms_NeverPassedToRemover()
    {
        var sibling = Path.Combine(Path.GetDirectoryName(_paths.AppDirectory)!, "NetworkTester2", "NetworkTester.exe");
        _reader.Rules[sibling] = 5;
        _reader.Rules[_paths.ExecutablePath] = 1;
        _remover.Report = new RemovalReport(1, 0, [], false, true, null);

        await Service().RemoveAsync("a.lee", CancellationToken.None);

        _reader.Asked.Should().OnlyContain(path => path == _paths.ExecutablePath);
        _remover.Requests.Should().Equal(_paths.ExecutablePath);
        var arguments = NetshCommand.DeleteRuleArguments(_remover.Requests.Single());
        arguments.Should().Contain("name=all").And.Contain("program=\"" + _paths.ExecutablePath + "\"");
        NetshFirewallRuleRemover.DeleteRuleArgumentsFormat.Should().Contain("name=all program=\"{0}\"", "name=all never goes without program=");
    }

    [Fact]
    public async Task RemoveFromPcService_ReaderThrows_ReportsAndStillLogs()
    {
        var service = new RemoveFromPcService(_paths, new ThrowingReader(), _remover, _firewall, _activity, _devices, new FakeLocalSystemInfo(),
            TimeProvider.System, NullLogger<RemoveFromPcService>.Instance);

        var result = await service.RemoveAsync("a.lee", CancellationToken.None);

        result.Succeeded.Should().BeFalse();
        result.Lines[^1].Should().StartWith("The rules could not be removed: ");
        _activity.Entries.Should().ContainSingle();
    }

    [Fact]
    public void RemoveFromPcService_ConfirmationText_SaysDeleteOnlyAndDataUntouched()
    {
        Service().ConfirmationText.Should().Be(
            "This deletes every Windows Firewall rule whose program is this NetworkTester.exe, including the ones Windows created from its own "
            + "prompt. Windows asks for administrator approval once. The data in this folder (data\\networktester.db and identity.key) is not "
            + "touched, and nothing is added.");
    }

    private RemoveFromPcService Service() => new(_paths, _reader, _remover, _firewall, _activity, _devices, new FakeLocalSystemInfo(),
        TimeProvider.System, NullLogger<RemoveFromPcService>.Instance);

    private sealed class ThrowingReader : IFirewallRuleReader
    {
        public int CountRulesForProgram(string exePath) => throw new InvalidOperationException("The firewall policy could not be read.");
    }
}

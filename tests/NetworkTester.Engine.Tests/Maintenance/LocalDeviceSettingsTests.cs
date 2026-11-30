using System.Globalization;
using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Time.Testing;
using NetworkTester.Domain.Activity;
using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Maintenance;
using NetworkTester.Engine.Persistence;
using NetworkTester.Engine.Platform;
using NetworkTester.Engine.Tests.Support.Fakes;
using NetworkTester.Engine.Tests.Support.Net;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Maintenance;

public sealed class LocalDeviceSettingsTests : IDisposable
{
    private readonly SandboxFolder _sandbox = new();
    private readonly FakeTimeProvider _time = TestTimes.NewFakeTime();
    private readonly InMemorySettingsStore _store = new();
    private readonly FakeDeviceStore _devices = new();
    private readonly FakeActivityLog _activity = new();
    private readonly RecordingEngineHost _engine = new();
    private readonly FakeLocalSystemInfo _system = new() { Hostname = "HQ-PC01" };
    private readonly List<(IPEndPoint Endpoint, ProtocolType Protocol)> _binds = [];

    public void Dispose() => _sandbox.Dispose();

    [Fact]
    public async Task LocalDeviceSettings_Load_DefaultsNameToHostname()
    {
        var settings = Create();

        var edit = await settings.LoadAsync(CancellationToken.None);

        edit.DeviceName.Should().Be("HQ-PC01");
        edit.ControlPortText.Should().Be("47200");
        edit.DataPortText.Should().Be("47201");
        edit.MaxThroughputText.Should().BeEmpty("blank follows each link's speed");
        (edit.MaxDurationValueText, edit.MaxDurationUnit).Should().Be(("1", Domain.Profiles.DurationUnit.Hours));
        edit.MaxStreamsText.Should().Be("4");
        edit.HeavyTestsPerHourText.Should().Be("6");
        edit.TimeServerOverrideText.Should().BeEmpty();
    }

    [Fact]
    public void LocalDeviceSettings_AddressSuggestions_FqdnFirstThenLocalIPv4s()
    {
        _system.Addresses.Clear();
        _system.Addresses.Add(new LocalAddress("Ethernet", IPAddress.Parse("10.1.2.3")));
        var settings = Create(domain: "example.lan");

        settings.AddressSuggestions().Should().Equal("hq-pc01.example.lan", "10.1.2.3");
        settings.AddressHint(LocalDeviceValidatorTests.Valid with { AdvertisedAddress = "10.1.2.3" })
            .Should().Be("An FQDN such as hq-pc01.example.lan keeps working when this PC's IP address changes.");
        Create(domain: null).AddressHint(LocalDeviceValidatorTests.Valid with { AdvertisedAddress = "10.1.2.3" })
            .Should().BeNull("no domain, no FQDN to suggest");
    }

    [Fact]
    public async Task LocalDeviceSettings_PortHeldByOtherSocket_InUseMessageWithBindableSuggestion()
    {
        using var held = PortReservation.ReserveStaticTcp();
        var settings = Create(bind: null, interfaceAddress: "127.0.0.1");
        _system.Addresses.Add(new LocalAddress("Loopback", IPAddress.Loopback));
        var edit = await settings.LoadAsync(CancellationToken.None) with { ControlPortText = Port(held.Port), DataPortText = Port(held.Port - 1) };

        var outcome = await settings.SaveAsync(edit, "a.lee", CancellationToken.None);

        outcome.Saved.Should().BeFalse();
        var suggested = outcome.SuggestedControlPort.Should().NotBeNull().And.Subject!.Value;
        outcome.Errors.Should().ContainSingle(e => e.Field == nameof(LocalDeviceEdit.ControlPortText))
            .Which.Text.Should().Be($"Port {held.Port} is in use by another program. {suggested} is free.");
        using var tcp = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { ExclusiveAddressUse = true };
        tcp.Bind(new IPEndPoint(IPAddress.Loopback, suggested));
        _store.Values.Should().BeEmpty("nothing is stored when a port cannot bind");
    }

    [Fact]
    public async Task LocalDeviceSettings_PortInExcludedRange_ReservedMessageAndSuggestionOutsideAllRanges()
    {
        _system.Excluded.Add(new PortRange(47200, 47299, IsUdp: false));
        _system.Excluded.Add(new PortRange(50000, 50059, IsUdp: false));
        var settings = Create(bind: (endpoint, _) => endpoint.Port is >= 47200 and <= 47299 ? SocketError.AccessDenied : null);
        var edit = await settings.LoadAsync(CancellationToken.None) with { ControlPortText = "47210", DataPortText = "50010" };

        var outcome = await settings.SaveAsync(edit, "a.lee", CancellationToken.None);

        outcome.Saved.Should().BeFalse();
        outcome.Errors.Should().ContainSingle(e => e.Field == nameof(LocalDeviceEdit.ControlPortText))
            .Which.Text.Should().Be("Port 47210 is reserved by Windows (excluded range). 47300 is free.");
        outcome.SuggestedControlPort.Should().Be(47300);
        _system.Excluded.Should().NotContain(r => outcome.SuggestedControlPort >= r.Start && outcome.SuggestedControlPort <= r.End);
    }

    [Fact]
    public async Task LocalDeviceSettings_SuggestionAfterExcludedRange_SkipsTheNextRangeToo()
    {
        _system.Excluded.Add(new PortRange(47200, 47299, IsUdp: false));
        _system.Excluded.Add(new PortRange(47300, 50059, IsUdp: false));
        var settings = Create(bind: (endpoint, _) => endpoint.Port is >= 47200 and <= 50059 ? SocketError.AccessDenied : null);
        var edit = await settings.LoadAsync(CancellationToken.None) with { ControlPortText = "47200", DataPortText = "50070" };

        var outcome = await settings.SaveAsync(edit, "a.lee", CancellationToken.None);

        outcome.SuggestedControlPort.Should().Be(50060);
        outcome.Errors.Single().Text.Should().Be("Port 47200 is reserved by Windows (excluded range). 50060 is free.");
    }

    [Fact]
    public async Task LocalDeviceSettings_PortsUnchanged_NoBindCheck()
    {
        _engine.Responder = ResponderStatus.Listening(new IPEndPoint(IPAddress.Any, 47200), _time.GetUtcNow());
        var settings = Create(bind: (_, _) => SocketError.AddressAlreadyInUse);
        var edit = await settings.LoadAsync(CancellationToken.None) with { DeviceName = "HQ" };

        var outcome = await settings.SaveAsync(edit, "a.lee", CancellationToken.None);

        outcome.Saved.Should().BeTrue("the Responder holds both ports now; they are not checked against itself (G9)");
        _binds.Should().BeEmpty();
    }

    [Fact]
    public async Task LocalDeviceSettings_Save_PersistsKeysAppliesAndLogsOneRowPerLimit()
    {
        _engine.Responder = ResponderStatus.Listening(new IPEndPoint(IPAddress.Any, 47200), _time.GetUtcNow());
        var settings = Create(bind: (_, _) => null);
        var edit = await settings.LoadAsync(CancellationToken.None) with
        {
            DeviceName = "HQ",
            ControlPortText = "47300",
            HeavyTestsPerHourText = "4",
            MaxStreamsText = "8",
        };

        var outcome = await settings.SaveAsync(edit, "a.lee", CancellationToken.None);

        outcome.Saved.Should().BeTrue();
        outcome.Errors.Should().BeEmpty();
        _engine.Applies.Should().Be(1);
        _store.Values.Should().Contain(SettingKeys.DeviceName, "HQ")
            .And.Contain(SettingKeys.PortsControl, "47300")
            .And.Contain(SettingKeys.LimitsMaxHeavyTestsPerHour, "4")
            .And.Contain(SettingKeys.LimitsMaxStreams, "8")
            .And.NotContainKey(SettingKeys.PortsData, "only changed keys are written");
        var limits = _activity.Entries.Where(e => e.Kind == ActivityKind.LimitsChanged).ToList();
        limits.Select(e => e.GrantedText).Should().Equal("Max streams 4 → 8", "Heavy tests per hour 6 → 4");
        limits.Should().AllSatisfy(e =>
        {
            e.EventText.Should().Be("Limits changed");
            e.DevicesText.Should().Be("HQ");
            e.StartedByText.Should().Be("a.lee");
            e.OutcomeText.Should().Be("Saved");
        });
        _activity.Entries.Should().ContainSingle(e => e.Kind == ActivityKind.SettingsChanged)
            .Which.GrantedText.Should().Be("Device name HQ-PC01 → HQ · Control port 47200 → 47300");
        outcome.ChangeLines.Should().Contain("Heavy tests per hour 6 → 4");
    }

    [Fact]
    public async Task LocalDeviceSettings_RebindFailsAfterSave_OutcomeCarriesPortMessage()
    {
        var settings = Create(bind: (_, _) => null);
        _engine.AfterApply = ResponderStatus.Failed(ResponderFailure.PortInUse, 47300, 47302);
        var edit = await settings.LoadAsync(CancellationToken.None) with { ControlPortText = "47300" };

        var outcome = await settings.SaveAsync(edit, "a.lee", CancellationToken.None);

        outcome.Saved.Should().BeTrue("the value stays saved; the Responder reports the failure (G8)");
        outcome.Errors.Should().ContainSingle().Which.Should().Be(new Domain.Validation.ValidationMessage(
            nameof(LocalDeviceEdit.ControlPortText), "Port 47300 is in use by another program. 47302 is free."));
        outcome.SuggestedControlPort.Should().Be(47302);
        outcome.Responder.IsListening.Should().BeFalse();
    }

    [Fact]
    public async Task LocalDeviceSettings_InvalidEdit_NothingPersisted()
    {
        var settings = Create(bind: (_, _) => null);
        var edit = await settings.LoadAsync(CancellationToken.None) with { ControlPortText = "80", HeavyTestsPerHourText = "4" };

        var outcome = await settings.SaveAsync(edit, "a.lee", CancellationToken.None);

        outcome.Saved.Should().BeFalse();
        outcome.Errors.Should().ContainSingle().Which.Text.Should().Be("Enter a port from 1024 to 65535.");
        _store.Values.Should().BeEmpty();
        _activity.Entries.Should().BeEmpty();
        _engine.Applies.Should().Be(0);
        _binds.Should().BeEmpty();
    }

    [Fact]
    public void LocalDeviceSettings_ResponderFailedAtStart_ErrorUnderTheFailingField()
    {
        _engine.Responder = ResponderStatus.Failed(ResponderFailure.ExcludedRange, 47201, 50000);
        var settings = Create();

        settings.ResponderErrors().Should().ContainSingle().Which.Should().Be(new Domain.Validation.ValidationMessage(
            nameof(LocalDeviceEdit.DataPortText), "Port 47201 is reserved by Windows (excluded range). 50000 is free."));
    }

    [Fact]
    public async Task PortsSheetBuilder_ConfiguredPortsAndExePath_NoLiterals()
    {
        var paths = new AppPaths(_sandbox.AppDirectory);
        await _devices.UpsertPeerAsync(Peer("Branch-02", "10.20.0.5"), CancellationToken.None);
        var settings = Create(options: new EngineOptions { ControlPort = 47300, DataPort = 47301, DeviceName = "HQ", AdvertisedAddress = "hq.example.lan" });

        var sheet = await settings.PortsSheetAsync(CancellationToken.None);

        sheet.Heading.Should().Be("Network Tester on HQ (hq.example.lan)");
        sheet.Lines.Select(l => (l.Label, l.Value, l.Detail)).Should().Equal(
            ("Program", paths.ExecutablePath, string.Empty),
            ("Inbound TCP", "47300", "control channel (TLS)"),
            ("Inbound TCP", "47301", "data (connect time, throughput)"),
            ("Inbound UDP", "47301", "data (latency probes, Find MTU)"),
            ("From", "the other Network Tester devices: Branch-02 (10.20.0.5)", string.Empty),
            ("Outbound", "nothing to open: a device that only starts tests needs no inbound rule.", string.Empty));
        sheet.Text.Should().Contain(paths.ExecutablePath).And.Contain("47300").And.NotContain("47200");
        sheet.Text.Should().StartWith("Network Tester on HQ (hq.example.lan)\r\n");
    }

    private static string Port(int port) => port.ToString(CultureInfo.InvariantCulture);

    private static PeerDevice Peer(string name, string address) => new(
        new DeviceId(Guid.NewGuid()), name, name.ToUpperInvariant(), address, address, Fingerprint.FromCertificateDer([1, 2, 3]), "1.0.0", 1,
        TestTimes.Start, "a.lee", DialDirections.Both, false, null, null, null);

    private LocalDeviceSettings Create(
        Func<IPEndPoint, ProtocolType, SocketError?>? bind = null, string? domain = null, string? interfaceAddress = null, EngineOptions? options = null)
    {
        options ??= new EngineOptions { InterfaceAddress = interfaceAddress };
        var ports = bind is null
            ? new PortAvailability(_system)
            : new PortAvailability(_system, (endpoint, protocol) =>
            {
                _binds.Add((endpoint, protocol));
                return bind(endpoint, protocol);
            });
        return new LocalDeviceSettings(_store, _devices, _system, _engine, _activity, ports, new FixedOptionsMonitor<EngineOptions>(options),
            new AppPaths(_sandbox.AppDirectory), _time, () => domain);
    }
}

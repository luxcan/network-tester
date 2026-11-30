using System.Diagnostics;
using System.Globalization;
using System.Net;
using Microsoft.Extensions.Hosting;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Peers;
using NetworkTester.Engine.Persistence;
using NetworkTester.Engine.Tests.Runs;
using NetworkTester.Engine.Tests.Support.Fakes;
using NetworkTester.Engine.Tests.Support.Loopback;
using NetworkTester.Engine.Tests.Support.Net;
using NetworkTester.Tests.Shared;
using DomainActivityKind = NetworkTester.Domain.Activity.ActivityKind;

namespace NetworkTester.Engine.Tests.Hosting;

public sealed class EngineHostTests
{
    [Fact]
    public async Task EngineHost_Started_ReportsListeningEndpointAndSince()
    {
        await using var pair = await LoopbackPair.StartAsync();
        var engine = pair.Initiator;

        var status = engine.Host.Responder;

        status.IsListening.Should().BeTrue();
        status.Failure.Should().BeNull();
        status.Endpoint.Should().Be(new IPEndPoint(IPAddress.Loopback, engine.ControlPort));
        status.SinceUtc.Should().BeCloseTo(TimeProvider.System.GetUtcNow(), TimeSpan.FromMinutes(1));
        engine.Logs.Lines.Should().Contain(l => l.Contains("Responder listening on 127.0.0.1:" + engine.ControlPort.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal));
    }

    [Fact]
    public async Task EngineHost_ControlPortInUse_ReportsFailureAndKeepsEngineRunning()
    {
        // Another program holds HQ's control port, a static one like 47200 (a walk upward from an ephemeral port meets
        // the suite's own TIME_WAIT sockets). Only HQ dials, so its peer link proves the engine runs on without a Responder.
        using var thief = PortReservation.ReserveStaticTcp();
        var settings = new Dictionary<string, string>
        {
            [SettingKeys.PortsControl] = thief.Port.ToString(CultureInfo.InvariantCulture),
            [SettingKeys.PortsData] = (thief.Port + 1).ToString(CultureInfo.InvariantCulture),
        };
        var options = new LoopbackOptions
        {
            StartEngines = false,
            InitiatorDials = DialDirections.ThisToPeer,
            ResponderDials = DialDirections.PeerToThis,
            InitiatorSettings = settings,
        };
        await using var pair = await LoopbackPair.StartAsync(options);
        await pair.Responder.StartAsync();

        await pair.Initiator.StartAsync();
        var status = pair.Initiator.Host.Responder;

        status.IsListening.Should().BeFalse();
        status.Failure.Should().Be(ResponderFailure.PortInUse);
        status.FailedPort.Should().Be(thief.Port);
        status.SuggestedPort.Should().NotBeNull().And.BeGreaterThan(thief.Port + 1, "the data port is never suggested for the control port");
        await AsyncAssert.CompletesAsync(LoopbackPair.WaitForStatusAsync(pair.Responder, pair.Initiator.Id, Reachability.Up));
    }

    [Fact]
    [Trait("Category", "Timing")]
    public async Task EngineHost_StopAppClosing_SendsStopAndByeWithinOneSecond()
    {
        var runner = new FakeTestRunner(TestKind.UdpEcho) { UntilCancelled = true };
        await using var pair = await LoopbackPair.StartAsync(RunCoordinatorTests.UntilCancelled(runner));
        await pair.WaitForPeerLinkAsync();
        var session = await pair.Initiator.Coordinator.StartAsync(pair.Request(ProfileKind.Latency), CancellationToken.None);
        await AsyncAssert.CompletesAsync(runner.FirstSecond);

        var watch = Stopwatch.StartNew();
        await pair.Initiator.Host.StopAsync(EngineStopReason.AppClosing, CancellationToken.None);
        watch.Stop();

        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(1.5), "the app close takes at most 1 s (generous bound, PRP 22)");
        var copy = await AsyncAssert.CompletesAsync(pair.Responder.Runs.WaitForAsync(r => r.Id == session.Id && r.Outcome.State != RunState.Running));
        copy.Outcome.Should().Be(RunOutcome.StoppedAppClosed("HQ"), "Stop{appClosing} reached the run connection");
        var closed = await AsyncAssert.CompletesAsync(pair.Responder.Activity.WaitForAsync(e => e.Kind == DomainActivityKind.AppClosed));
        closed.DevicesText.Should().Be("HQ", "Bye{appClosing} reached the peer link");
        await AsyncAssert.CompletesAsync(LoopbackPair.WaitForStatusAsync(pair.Responder, pair.Initiator.Id, Reachability.NotRunning));
    }

    [Fact]
    public async Task EngineHost_StopAppClosingDuringRun_LocalRunSavedStoppedAppClosedAtThisDevice()
    {
        var runner = new FakeTestRunner(TestKind.UdpEcho) { UntilCancelled = true };
        await using var pair = await LoopbackPair.StartAsync(RunCoordinatorTests.UntilCancelled(runner));
        var session = await pair.Initiator.Coordinator.StartAsync(pair.Request(ProfileKind.Latency), CancellationToken.None);
        await AsyncAssert.CompletesAsync(runner.FirstSecond);

        await pair.Initiator.Host.StopAsync(EngineStopReason.AppClosing, CancellationToken.None);

        var stored = pair.Initiator.Runs.Runs.Should().ContainSingle().Subject;
        stored.Outcome.Should().Be(RunOutcome.StoppedAppClosed("HQ"), "an orderly close saves the run itself, never leaving it Running (G7)");
        stored.Outcome.DisplayText.Should().Be("Stopped: app closed at HQ · partial");
        stored.EndedUtc.Should().NotBeNull();
        session.Completion.IsCompletedSuccessfully.Should().BeTrue();
    }

    [Fact]
    public async Task EngineHost_StartTwice_IsIdempotent()
    {
        await using var pair = await LoopbackPair.StartAsync(new LoopbackOptions { StartEngines = false });
        var engine = pair.Initiator;
        engine.ReleasePort();

        await ((IHostedService)engine.Host).StartAsync(CancellationToken.None);
        var first = engine.Host.Responder;
        await engine.Host.StartAsync(CancellationToken.None);

        engine.Host.Responder.Should().BeSameAs(first, "the second start changes nothing");
        first.IsListening.Should().BeTrue();
    }

    [Fact]
    public async Task EngineHost_ApplySettingsAddressChanged_SendsAddressAnnounceOnEveryPeerLink()
    {
        await using var pair = await LoopbackPair.StartAsync();
        await pair.WaitForPeerLinkAsync();
        var before = pair.Initiator.Address;
        var after = "localhost:" + pair.Initiator.ControlPort.ToString(CultureInfo.InvariantCulture);
        pair.Initiator.Settings.Set(SettingKeys.DeviceAdvertisedAddress, after);

        await pair.Initiator.Host.ApplySettingsAsync(CancellationToken.None);
        var row = await AsyncAssert.CompletesAsync(pair.Responder.Activity.WaitForAsync(e => e.Kind == DomainActivityKind.AddressChanged));

        var stored = (await pair.Responder.Devices.FindPeerAsync(pair.Initiator.Id, CancellationToken.None))!;
        stored.AdvertisedAddress.Should().Be(after);
        stored.PreviousAddress.Should().Be(before);
        stored.AddressChangedUtc.Should().NotBeNull();
        row.EventText.Should().Be("Address changed");
        row.DevicesText.Should().Be("HQ");
        row.GrantedText.Should().Be(before + " → " + after);
        row.OutcomeText.Should().Be("Saved");
    }

    [Fact]
    public async Task EngineHost_DeviceNameCleared_FallsBackToHostname()
    {
        await using var pair = await LoopbackPair.StartAsync();
        pair.Initiator.Settings.Set(SettingKeys.DeviceName, string.Empty);

        await pair.Initiator.Host.ApplySettingsAsync(CancellationToken.None);

        var local = (await pair.Initiator.Devices.GetLocalAsync(CancellationToken.None))!;
        local.Name.Should().Be("hq.example.lan", "a blank device name means the hostname (EngineOptions.DeviceName null)");
    }

    [Fact]
    public async Task EngineHost_RetentionTimer_RunsFiveMinutesAfterStartAndHourly()
    {
        var time = TestTimes.NewFakeTime();
        await using var pair = await LoopbackPair.StartAsync(new LoopbackOptions { Time = time });
        var maintenance = (InMemoryStorageMaintenance)pair.Initiator.Get<IStorageMaintenance>();

        time.Advance(TimeSpan.FromMinutes(4));
        var early = maintenance.RetentionPasses;
        time.Advance(TimeSpan.FromMinutes(1));
        var first = maintenance.RetentionPasses;
        maintenance.FailWith = new IOException("disk gone");
        time.Advance(TimeSpan.FromHours(1));
        maintenance.FailWith = null;
        time.Advance(TimeSpan.FromHours(1));

        early.Should().Be(0);
        first.Should().Be(1);
        maintenance.RetentionPasses.Should().Be(3, "a failed pass is logged and the next one still runs");
    }
}

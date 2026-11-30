using System.Collections.Concurrent;
using System.Threading.Channels;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NetworkTester.Domain;
using NetworkTester.Domain.Activity;
using NetworkTester.Domain.Clock;
using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Control;
using NetworkTester.Engine.Peers;
using NetworkTester.Engine.Sessions;
using NetworkTester.Engine.Tests.Support.Control;
using NetworkTester.Engine.Tests.Support.Fakes;
using NetworkTester.Engine.Tests.Support.Loopback;
using NetworkTester.Protocol.Messages;
using NetworkTester.Protocol.Serialization;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Peers;

public sealed class PeerLinkManagerTests
{
    [Fact]
    public async Task PeerLinkManager_BothCanDial_LowerDeviceIdDials()
    {
        await using var pair = await LoopbackPair.StartAsync(new LoopbackOptions { StartEngines = false });
        var inbound = new ConcurrentDictionary<DeviceId, int>();
        void Count(LoopbackEngine engine) => engine.Listener.AuthenticatedConnectionAccepted += (_, e) =>
        {
            if (e.Purpose == ControlPurposes.PeerLink)
            {
                inbound.AddOrUpdate(engine.Id, 1, (_, n) => n + 1);
            }
        };
        Count(pair.Initiator);
        Count(pair.Responder);

        await pair.Initiator.StartAsync();
        await pair.Responder.StartAsync();
        await pair.WaitForPeerLinkAsync();

        var (lower, higher) = pair.Initiator.Id < pair.Responder.Id ? (pair.Initiator, pair.Responder) : (pair.Responder, pair.Initiator);
        inbound.GetValueOrDefault(higher.Id).Should().Be(1, "the lower DeviceId is the designated dialler (G8)");
        inbound.GetValueOrDefault(lower.Id).Should().Be(0);
    }

    [Fact]
    public async Task PeerLinkManager_OnlyPeerCanDial_WaitsForInbound()
    {
        var options = new LoopbackOptions { StartEngines = false, InitiatorDials = DialDirections.PeerToThis, ResponderDials = DialDirections.ThisToPeer };
        await using var pair = await LoopbackPair.StartAsync(options);
        var initiatorAccepted = 0;
        var responderAccepted = 0;
        pair.Initiator.Listener.AuthenticatedConnectionAccepted += (_, e) => initiatorAccepted += e.Purpose == ControlPurposes.PeerLink ? 1 : 0;
        pair.Responder.Listener.AuthenticatedConnectionAccepted += (_, e) => responderAccepted += e.Purpose == ControlPurposes.PeerLink ? 1 : 0;

        await pair.Initiator.StartAsync();
        await pair.Responder.StartAsync();
        await pair.WaitForPeerLinkAsync();

        initiatorAccepted.Should().Be(1, "HQ cannot dial Branch-02, so it waits for Branch-02's link");
        responderAccepted.Should().Be(0);
    }

    [Fact]
    public async Task PeerLinkManager_ByeAppClosing_PeerNotRunningAndActivityRow()
    {
        await using var pair = await LoopbackPair.StartAsync();
        await pair.WaitForPeerLinkAsync();

        await pair.Responder.Host.StopAsync(NetworkTester.Engine.Hosting.EngineStopReason.AppClosing, CancellationToken.None);
        var view = await AsyncAssert.CompletesAsync(LoopbackPair.WaitForStatusAsync(pair.Initiator, pair.Responder.Id, Reachability.NotRunning));
        var row = await AsyncAssert.CompletesAsync(pair.Initiator.Activity.WaitForAsync(e => e.Kind == ActivityKind.AppClosed));

        view.Status.RunTestDisabledReason.Should().Be("Branch-02's app is closed", "PRP 14: Main.dc.html's tooltip wording");
        row.EventText.Should().Be("App closed");
        row.DevicesText.Should().Be("Branch-02");
        row.StartedByText.Should().Be("—");
        row.GrantedText.Should().Be("—");
        row.VolumeBytes.Should().BeNull();
        row.OutcomeText.Should().Be("Not running (app closed)");
        row.OutcomeTone.Should().Be(OutcomeTone.Muted);
    }

    [Fact]
    public async Task PeerLinkManager_DialRefused_PeerNotRunning()
    {
        await using var fixture = await Fixture.StartAsync(new DialOutcome(null, DialFailure.Refused, "Network Tester is not running there."));

        var facts = await fixture.FactsAfterDialAsync();

        ReachabilityRules.Evaluate(fixture.Peer, facts, fixture.Time.GetUtcNow()).Should().Be(Reachability.NotRunning, "TCP refused on the control port = not running (FEATURES 2.2)");
    }

    [Fact]
    public async Task PeerLinkManager_DialTimedOut_PeerNotNotRunning()
    {
        await using var fixture = await Fixture.StartAsync(new DialOutcome(null, DialFailure.TimedOut, "No answer"));

        var facts = await fixture.FactsAfterDialAsync();

        ReachabilityRules.Evaluate(fixture.Peer, facts, fixture.Time.GetUtcNow()).Should().Be(Reachability.Unknown, "a timeout is a firewall drop or a dead path, not a closed app");
    }

    [Fact]
    public async Task PeerLinkManager_Redial_ReResolvesFqdnEachConnect()
    {
        await using var fixture = await Fixture.StartAsync(new DialOutcome(null, DialFailure.TimedOut, "No answer"), "branch02.example.lan");

        await fixture.NextDialAsync();
        fixture.Time.Advance(await fixture.NextDelayAsync());
        await fixture.NextDialAsync();

        fixture.Requests.Select(r => r.Host).Should().Equal(["branch02.example.lan", "branch02.example.lan"],
            "every dial names the host, so the dialler resolves it again (no cached IP, FEATURES 2.1)");
        fixture.Requests.Should().OnlyContain(r => r.Purpose == ControlPurposes.PeerLink && r.Port == 47200);
    }

    [Fact]
    public async Task PeerLinkManager_LinkDrops_RedialsWithBackoff()
    {
        await using var first = await TestIdentity.CreateAsync();
        await using var second = await TestIdentity.CreateAsync();
        await using var tls = await TlsLoopback.ConnectAsync(first.Identity, second.Identity);
        var time = TestTimes.NewFakeTime();
        var server = tls.ServerConnection(time);
        await using var fixture = await Fixture.StartAsync(new DialOutcome(tls.ClientConnection(time, ControlPurposes.PeerLink), null, null), time: time);
        await fixture.NextDialAsync();
        (await AsyncAssert.CompletesAsync(server.ReceiveAsync(CancellationToken.None).AsTask()))!.Type.Should().Be(MessageTypes.PeerStatus);
        fixture.Outcome = new DialOutcome(null, DialFailure.TimedOut, "No answer");

        await server.CloseAsync(CancellationToken.None);
        var delays = new List<TimeSpan>();
        for (var i = 0; i < 3; i++)
        {
            var delay = await fixture.NextDelayAsync();
            delays.Add(delay);
            time.Advance(delay);
            await fixture.NextDialAsync();
        }

        delays.Should().Equal(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(20));
    }

    [Fact]
    public async Task PeerLinkManager_TwoLinksForOnePair_KeepsDesignatedOne()
    {
        await using var pair = await LoopbackPair.StartAsync();
        await pair.WaitForPeerLinkAsync();
        var (designated, other) = pair.Initiator.Id < pair.Responder.Id ? (pair.Initiator, pair.Responder) : (pair.Responder, pair.Initiator);

        var extra = await AsyncAssert.CompletesAsync(other.Dialer.DialAsync(
            new DialRequest("127.0.0.1", designated.ControlPort, ControlPurposes.PeerLink, designated.Id, designated.Name), CancellationToken.None));
        var frames = new List<string>();
        while (await AsyncAssert.CompletesAsync(extra.Connection!.ReceiveAsync(CancellationToken.None).AsTask()) is { } frame)
        {
            frames.Add(frame.Type);
        }

        frames.Should().Contain(MessageTypes.Bye, "the second link is the non-designated side's and is closed with Bye{done}");
        designated.Links.IsConnected(other.Id).Should().BeTrue("the designated dialler's link is kept");
        other.Links.IsConnected(designated.Id).Should().BeTrue();
    }

    [Fact]
    public async Task PeerLinkManager_AddressAnnounce_StoresPreviousAndChangedTime()
    {
        await using var first = await TestIdentity.CreateAsync();
        await using var second = await TestIdentity.CreateAsync();
        await using var tls = await TlsLoopback.ConnectAsync(first.Identity, second.Identity);
        var time = TestTimes.NewFakeTime();
        var server = tls.ServerConnection(time);
        await using var fixture = await Fixture.StartAsync(new DialOutcome(tls.ClientConnection(time, ControlPurposes.PeerLink), null, null), time: time);
        await fixture.NextDialAsync();
        (await AsyncAssert.CompletesAsync(server.ReceiveAsync(CancellationToken.None).AsTask()))!.Type.Should().Be(MessageTypes.PeerStatus);

        await server.SendAsync(MessageTypes.AddressAnnounce, new AddressAnnounceBody("10.20.0.9"), null, CancellationToken.None);
        var row = await AsyncAssert.CompletesAsync(fixture.Activity.WaitForAsync(e => e.Kind == ActivityKind.AddressChanged));

        var stored = (await fixture.Devices.FindPeerAsync(fixture.Peer.Id, CancellationToken.None))!;
        stored.AdvertisedAddress.Should().Be("10.20.0.9");
        stored.PreviousAddress.Should().Be("10.20.0.5");
        stored.AddressChangedUtc.Should().Be(time.GetUtcNow());
        row.EventText.Should().Be("Address changed");
        row.DevicesText.Should().Be("Branch-02");
        row.GrantedText.Should().Be("10.20.0.5 → 10.20.0.9");
        row.OutcomeText.Should().Be("Saved");
    }

    [Fact]
    public async Task PeerLinkManager_HeavyLeaseTakenAndReleased_PeerSeesBusyThenFree()
    {
        await using var pair = await LoopbackPair.StartAsync();
        await pair.WaitForPeerLinkAsync();
        var run = NetworkTester.Domain.Runs.RunId.New();

        pair.Responder.Lease.TryAcquire(run, new BusyInfo("r.singh", "Branch-03", default), TimeSpan.FromMinutes(1)).Should().BeTrue();
        var busy = await AsyncAssert.CompletesAsync(LoopbackPair.WaitForViewAsync(pair.Initiator, pair.Responder.Id, v => v.Status.Busy is not null));
        pair.Responder.Lease.Release(run);
        var free = await AsyncAssert.CompletesAsync(LoopbackPair.WaitForViewAsync(pair.Initiator, pair.Responder.Id, v => v.Status.Busy is null));

        busy.Status.Busy!.UserName.Should().Be("r.singh", "PeerStatus is sent again when the lease is taken after the link is up");
        busy.Status.Busy.FromDevice.Should().Be("Branch-03");
        free.Status.Busy.Should().BeNull("and again when it is released");
    }

    [Fact]
    public async Task PeerLinkManager_WallClockSteppedBack_ClockStatusStillSentWithin10s()
    {
        await using var first = await TestIdentity.CreateAsync();
        await using var second = await TestIdentity.CreateAsync();
        await using var tls = await TlsLoopback.ConnectAsync(first.Identity, second.Identity);
        var time = TestTimes.NewFakeTime();
        var wall = new SteppableWallTime(time);
        var server = tls.ServerConnection(time);
        await using var fixture = await Fixture.StartAsync(new DialOutcome(tls.ClientConnection(time, ControlPurposes.PeerLink), null, null), time: time, managerTime: wall);
        await fixture.NextDialAsync();
        (await NextPeerStatusAsync(server)).Clock.Kind.Should().Be(ClockStatusKind.Unknown, "the link-up PeerStatus");
        fixture.Clock.Set(new ClockStatus(ClockStatusKind.Synced, 0.5, null));
        (await NextPeerStatusAsync(server)).Clock.Kind.Should().Be(ClockStatusKind.Synced);

        // The wall clock is set back 1 h (the step that turns this device Red); the 10 s debounce must not stretch to 1 h.
        wall.Offset = -TimeSpan.FromHours(1);
        fixture.Clock.Set(new ClockStatus(ClockStatusKind.OutOfSync, null, "The clock stepped by 1.0 h."));
        var sent = NextPeerStatusAsync(server);
        time.Advance(NetworkTesterDefaults.PeerStatusMinInterval);

        (await sent).Clock.Kind.Should().Be(ClockStatusKind.OutOfSync);
    }

    private static async Task<PeerStatusBody> NextPeerStatusAsync(ControlConnection server)
    {
        while (true)
        {
            var frame = await AsyncAssert.CompletesAsync(server.ReceiveAsync(CancellationToken.None).AsTask());
            frame.Should().NotBeNull("the link stays open");
            if (frame!.Type == MessageTypes.PeerStatus)
            {
                return MessageSerializer.Unwrap<PeerStatusBody>(frame);
            }
        }
    }

    /// <summary>A <see cref="FakeTimeProvider"/>'s timers and timestamps with a wall clock the test can step back.</summary>
    private sealed class SteppableWallTime(FakeTimeProvider time) : TimeProvider
    {
        public TimeSpan Offset { get; set; }

        public override DateTimeOffset GetUtcNow() => time.GetUtcNow() + Offset;

        public override long GetTimestamp() => time.GetTimestamp();

        public override long TimestampFrequency => time.TimestampFrequency;

        public override TimeZoneInfo LocalTimeZone => time.LocalTimeZone;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
            time.CreateTimer(callback, state, dueTime, period);
    }

    /// <summary>A <see cref="PeerLinkManager"/> on fakes: this device has the lower id, so it is the designated dialler.</summary>
    private sealed class Fixture : IAsyncDisposable
    {
        private readonly Channel<DialRequest> _dials = Channel.CreateUnbounded<DialRequest>();
        private readonly Channel<TimeSpan> _delays = Channel.CreateUnbounded<TimeSpan>();

        private Fixture(FakeTimeProvider time, DialOutcome outcome)
        {
            Time = time;
            Outcome = outcome;
        }

        public FakeTimeProvider Time { get; }

        public DialOutcome Outcome { get; set; }

        public ConcurrentQueue<DialRequest> Requests { get; } = new();

        public PeerDevice Peer { get; private set; } = null!;

        public PeerLinkManager Manager { get; private set; } = null!;

        public FakeDeviceStore Devices { get; } = new();

        public FakeActivityLog Activity { get; } = new();

        public FakeClockCheckService Clock { get; } = new();

        /// <summary><paramref name="managerTime"/>: the manager's own provider, when it must differ from the fake (a stepped wall clock).</summary>
        public static async Task<Fixture> StartAsync(
            DialOutcome outcome, string peerAddress = "10.20.0.5", FakeTimeProvider? time = null, TimeProvider? managerTime = null)
        {
            var fixture = new Fixture(time ?? TestTimes.NewFakeTime(), outcome);
            var devices = fixture.Devices;
            var local = new LocalDevice(new DeviceId(Guid.Parse("00000000-0000-0000-0000-000000000001")), "HQ", "hq.example.lan", "10.20.0.4", null, 47200, 47201);
            fixture.Peer = new PeerDevice(new DeviceId(Guid.Parse("FFFFFFFF-0000-0000-0000-000000000002")), "Branch-02", "branch02.example.lan", peerAddress,
                null, default, "1.0.0", 1, TestTimes.Start, "a.lee", DialDirections.Both, false, null, null, null);
            await devices.SaveLocalAsync(local, CancellationToken.None);
            await devices.UpsertPeerAsync(fixture.Peer, CancellationToken.None);
            fixture.Manager = new PeerLinkManager(
                devices, new RecordingDialer(fixture), fixture.Activity, new HeavyLease(fixture.Time), fixture.Clock, [], managerTime ?? fixture.Time, NullLogger<PeerLinkManager>.Instance);
            fixture.Manager.RedialScheduled += (_, delay) => fixture._delays.Writer.TryWrite(delay);
            await fixture.Manager.StartAsync(CancellationToken.None);
            return fixture;
        }

        public async Task NextDialAsync() => await AsyncAssert.CompletesAsync(_dials.Reader.ReadAsync().AsTask());

        public async Task<TimeSpan> NextDelayAsync() => await AsyncAssert.CompletesAsync(_delays.Reader.ReadAsync().AsTask());

        /// <summary>The facts once the first dial has been answered and its result recorded.</summary>
        public async Task<PeerLinkFacts> FactsAfterDialAsync()
        {
            await NextDialAsync();
            await NextDelayAsync();
            return Manager.FactsOf(Peer.Id);
        }

        public async ValueTask DisposeAsync() => await Manager.DisposeAsync();

        private sealed class RecordingDialer(Fixture fixture) : IControlDialer
        {
            public Task<DialOutcome> DialAsync(DialRequest request, CancellationToken ct)
            {
                fixture.Requests.Enqueue(request);
                fixture._dials.Writer.TryWrite(request);
                return Task.FromResult(fixture.Outcome);
            }
        }
    }
}

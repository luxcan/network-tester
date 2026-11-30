using System.Text.Json;
using NetworkTester.Domain;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Limits;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Control;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Persistence;
using NetworkTester.Engine.Sessions;
using NetworkTester.Engine.Tests.Runs;
using NetworkTester.Engine.Tests.Support.Control;
using NetworkTester.Engine.Tests.Support.Fakes;
using NetworkTester.Engine.Tests.Support.Loopback;
using NetworkTester.Protocol;
using NetworkTester.Protocol.Framing;
using NetworkTester.Protocol.Messages;
using NetworkTester.Protocol.Probes;
using NetworkTester.Protocol.Serialization;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Sessions;

public sealed class ResponderSessionHostTests
{
    private static readonly UdpEchoSpec s_lightEcho = UdpEchoSpec.Default(TimeSpan.FromSeconds(30));

    private static TcpThroughputSpec Throughput(int rateMbps = 10) =>
        new(TestDirection.InitiatorToResponder, rateMbps, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(2), 4, 128 * 1024, null);

    [Fact]
    public async Task ResponderSessionHost_TestRequest_ArmsSessionBeforeAccept()
    {
        await using var pair = await LoopbackPair.StartAsync();
        await using var connection = await pair.Initiator.DialTestAsync(pair.Responder);

        var reply = await RequestAsync(connection, RunId.New(), s_lightEcho);
        var armedWhenRead = pair.Responder.Sessions.TryGetArmed(SessionToken.FromBytes(Accept(reply).SessionToken), out var armed);

        armedWhenRead.Should().BeTrue("the session is armed BEFORE TestAccept is sent (P-4.1, P-12.1)");
        armed!.SourceAddress.Should().Be(System.Net.IPAddress.Loopback);
        armed.Peer.Should().Be(pair.Initiator.Id);
        Accept(reply).MacKey.Should().HaveCount(ProbeMac.KeyLength);
        Accept(reply).ExpiresAfterMs.Should().Be(40_000, "granted 30 s + 10 s");
    }

    [Fact]
    public async Task ResponderSessionHost_Preflight_GrantsWithoutArming()
    {
        await using var pair = await LoopbackPair.StartAsync();
        await using var connection = await pair.Initiator.DialTestAsync(pair.Responder);

        var reply = await RequestAsync(connection, RunId.New(), s_lightEcho, preflight: true);

        Accept(reply).SessionToken.Should().BeEmpty();
        Accept(reply).MacKey.Should().BeEmpty();
        Accept(reply).Granted.Should().Be(s_lightEcho);
        pair.Responder.Sessions.LightSessionCount.Should().Be(0);
        pair.Responder.Runs.Runs.Should().BeEmpty();
    }

    [Fact]
    public async Task ResponderSessionHost_RateAboveLimit_GrantsClampedWithReason()
    {
        var settings = new Dictionary<string, string> { [SettingKeys.LimitsMaxThroughputMbps] = "600" };
        await using var pair = await LoopbackPair.StartAsync(new LoopbackOptions { ResponderSettings = settings });
        await pair.Responder.Devices.SaveLinkSettingsAsync(LinkSettings.DefaultFor(pair.Initiator.Id) with { LinkSpeedMbps = 1000 }, CancellationToken.None);
        await using var connection = await pair.Initiator.DialTestAsync(pair.Responder);

        var reply = await RequestAsync(connection, RunId.New(), Throughput(800), ProfileKind.Throughput, PhaseKind.ThroughputForward);

        ((TcpThroughputSpec)Accept(reply).Granted).RateMbps.Should().Be(600);
        Accept(reply).GrantReasons.Should().Equal("Branch-02 allows at most 600 Mbit/s, so the test runs at that.");
        Accept(reply).Heavy.Should().BeTrue();
    }

    [Fact]
    public async Task ResponderSessionHost_ThroughputNotAllowed_RejectsNotAllowed()
    {
        await using var pair = await LoopbackPair.StartAsync();
        await pair.Responder.Devices.SaveLinkSettingsAsync(LinkSettings.DefaultFor(pair.Initiator.Id) with { AllowThroughputFromPeer = false }, CancellationToken.None);
        await using var connection = await pair.Initiator.DialTestAsync(pair.Responder);

        var reply = await RequestAsync(connection, RunId.New(), Throughput(), ProfileKind.Throughput, PhaseKind.ThroughputForward);

        Reject(reply).Reason.Should().Be(TestRejectReason.NotAllowed);
        Reject(reply).Detail.Should().Be("Branch-02 does not allow throughput tests from HQ.");
        pair.Responder.Sessions.Count.Should().Be(0);
    }

    [Fact]
    public async Task ResponderSessionHost_HeavyLeaseHeld_RejectsBusyWithWhoAndUntil()
    {
        await using var pair = await LoopbackPair.StartAsync();
        pair.Responder.Lease.TryAcquire(RunId.New(), new BusyInfo("r.singh", "Branch-03", default), TimeSpan.FromSeconds(30)).Should().BeTrue();
        var until = pair.Responder.Lease.Holder!.UntilUtc;
        await using var connection = await pair.Initiator.DialTestAsync(pair.Responder);

        var reply = await RequestAsync(connection, RunId.New(), Throughput(), ProfileKind.Throughput, PhaseKind.ThroughputForward);

        Reject(reply).Reason.Should().Be(TestRejectReason.Busy);
        Reject(reply).Busy.Should().Be(new BusyInfoDto("r.singh", "Branch-03", until));
    }

    [Fact]
    public async Task ResponderSessionHost_SeventhHeavyTestInOneHour_RefusedWithDomainReason()
    {
        await using var pair = await LoopbackPair.StartAsync();
        for (var i = 0; i < NetworkTesterDefaults.MaxHeavyTestsPerHour; i++)
        {
            await using (var connection = await pair.Initiator.DialTestAsync(pair.Responder))
            {
                Accept(await RequestAsync(connection, RunId.New(), Throughput(), ProfileKind.Throughput, PhaseKind.ThroughputForward));
            }

            await RunCoordinatorTests.WaitIdleAsync(pair.Responder);
        }

        await using var seventh = await pair.Initiator.DialTestAsync(pair.Responder);
        var reply = await RequestAsync(seventh, RunId.New(), Throughput(), ProfileKind.Throughput, PhaseKind.ThroughputForward);

        Reject(reply).Reason.Should().Be(TestRejectReason.LimitExceeded);
        Reject(reply).Detail.Should().Be("Branch-02 allows at most 6 heavy tests per hour; try again later.", "the refusal and its text come from LimitPolicy.Grant");
    }

    [Fact]
    public async Task ResponderSessionHost_HeavyTestsBeforeRestart_StillCountTowardTheHourlyCap()
    {
        await using var pair = await LoopbackPair.StartAsync(new LoopbackOptions { StartEngines = false });
        var now = TimeProvider.System.GetUtcNow();
        for (var i = 0; i < NetworkTesterDefaults.MaxHeavyTestsPerHour; i++)
        {
            await pair.Responder.Runs.CreateAsync(ServedHeavyRun(pair.Initiator.Id, now.AddMinutes(-10 - i)), CancellationToken.None);
        }

        await pair.Initiator.StartAsync();
        await pair.Responder.StartAsync();
        await using var connection = await pair.Initiator.DialTestAsync(pair.Responder);
        var reply = await RequestAsync(connection, RunId.New(), Throughput(), ProfileKind.Throughput, PhaseKind.ThroughputForward);

        Reject(reply).Reason.Should().Be(TestRejectReason.LimitExceeded, "the count is seeded from the stored responder copies at start (G15)");
    }

    [Fact]
    public async Task ResponderSessionHost_NinthLightSession_RejectsBusy()
    {
        await using var pair = await LoopbackPair.StartAsync();
        await using var connection = await pair.Initiator.DialTestAsync(pair.Responder);
        var run = RunId.New();
        for (var i = 0; i < NetworkTesterDefaults.MaxLightLatencySessions; i++)
        {
            Accept(await RequestAsync(connection, run, s_lightEcho));
        }

        var ninth = await RequestAsync(connection, run, s_lightEcho);

        Reject(ninth).Reason.Should().Be(TestRejectReason.Busy, "at most 8 light sessions per responder (P-9.4)");
        Reject(ninth).Detail.Should().Be("light sessions");
        pair.Responder.Sessions.LightSessionCount.Should().Be(8);
    }

    [Fact]
    public async Task ResponderSessionHost_SecondLatencyRunOnPair_RejectsBusyLatencyRun()
    {
        var runner = new FakeTestRunner(TestKind.UdpEcho) { UntilCancelled = true };
        await using var pair = await LoopbackPair.StartAsync(RunCoordinatorTests.UntilCancelled(runner));
        var first = await pair.Initiator.Coordinator.StartAsync(pair.Request(ProfileKind.Latency), CancellationToken.None);
        await AsyncAssert.CompletesAsync(runner.FirstSecond);
        await using var connection = await pair.Initiator.DialTestAsync(pair.Responder);

        var sameDirection = await RequestAsync(connection, RunId.New(), s_lightEcho, ProfileKind.Latency);
        var otherDirection = () => pair.Responder.Coordinator.StartAsync(
            new RunRequest(pair.Initiator.Id, ProfileKind.Latency, null, null, null, new ReportedUser("r.singh", "Branch-02")), CancellationToken.None);

        Reject(sameDirection).Reason.Should().Be(TestRejectReason.Busy);
        Reject(sameDirection).Detail.Should().Be("latencyRun", "one Latency run per pair at a time (P-9.5)");
        (await otherDirection.Should().ThrowAsync<InvalidOperationException>()).Which.Message.Should().Be("A Latency run is already in progress on this pair.");
        await first.StopAsync("a.lee", CancellationToken.None);
    }

    [Fact]
    public async Task ResponderSessionHost_UnknownKind_RejectsUnknownKind()
    {
        await using var pair = await LoopbackPair.StartAsync();
        await using var stream = (await RawTlsClient.ConnectAsync(pair.Initiator.Identity, pair.Responder.ControlPort))!;
        await RawFrames.WriteAsync(stream, RawFrames.Envelope(MessageTypes.Hello, RawTlsClient.Hello(pair.Initiator.Id.Value, HelloPurpose.Test), seq: 1));
        (await AsyncAssert.CompletesAsync(RawFrames.ReadAsync(stream)))!.Type.Should().Be(MessageTypes.HelloAck);
        var run = RunId.New();
        var valid = MessageSerializer.Wrap(MessageTypes.TestRequest, RequestBody(s_lightEcho, ProfileKind.QuickCheck, PhaseKind.Latency, preflight: true), run, 2);
        var hostile = valid.Body.GetRawText().Replace("\"udpEcho\"", "\"udpBlast\"", StringComparison.Ordinal);
        using var document = JsonDocument.Parse(hostile);

        await RawFrames.WriteAsync(stream, new Envelope(MessageTypes.TestRequest, ProtocolVersions.Max, run, 2, document.RootElement.Clone()));
        var reply = await AsyncAssert.CompletesAsync(RawFrames.ReadAsync(stream));
        await RawFrames.WriteAsync(stream, valid with { Seq = 3 });
        var afterwards = await AsyncAssert.CompletesAsync(RawFrames.ReadAsync(stream));

        reply!.Type.Should().Be(MessageTypes.TestReject);
        MessageSerializer.Unwrap<TestRejectBody>(reply).Reason.Should().Be(TestRejectReason.UnknownKind, "G13: refused, not a BadMessage");
        afterwards!.Type.Should().Be(MessageTypes.TestAccept, "the connection is kept");
    }

    [Fact]
    public async Task ResponderSessionHost_InitiatorFallsSilent_DeadManEndsSessionAtGrantedPlusFive()
    {
        var time = TestTimes.NewFakeTime();
        var serving = new FakeTestResponder(TestKind.TcpThroughput) { UntilCancelled = true };
        var options = new LoopbackOptions
        {
            Time = time,
            Responders = [serving, new FakeTestResponder(TestKind.UdpEcho), new FakeTestResponder(TestKind.TcpConnect), new FakeTestResponder(TestKind.PathMtu)],
        };
        await using var pair = await LoopbackPair.StartAsync(options);
        await using var connection = await pair.Initiator.DialTestAsync(pair.Responder);
        var run = RunId.New();

        // SessionEnded comes after the host disarmed the session; the fake's own Ended comes before (PRP 10 run: a race).
        var sessionEnded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        pair.Responder.Responder.SessionEnded += (_, _) => sessionEnded.TrySetResult();
        var token = SessionToken.FromBytes(Accept(await RequestAsync(connection, run, Throughput(), ProfileKind.Throughput, PhaseKind.ThroughputForward)).SessionToken);
        await connection.SendAsync(MessageTypes.Start, new StartBody(), run, CancellationToken.None);
        await AsyncAssert.CompletesAsync(serving.Served);

        // Granted = 2 s warm-up + 10 s. Dead-man at granted + 5 s after Start; lease and session expiry at granted + 10 s.
        time.Advance(TimeSpan.FromSeconds(16));
        var armedAt16 = pair.Responder.Sessions.TryGetArmed(token, out _);
        time.Advance(TimeSpan.FromSeconds(1));
        await AsyncAssert.CompletesAsync(sessionEnded.Task);
        var leaseAt17 = pair.Responder.Lease.Holder;
        time.Advance(TimeSpan.FromSeconds(5));

        armedAt16.Should().BeTrue();
        serving.WasCancelled.Should().BeTrue("the dead-man ends the session at granted + 5 s (P-12.5)");
        pair.Responder.Sessions.TryGetArmed(token, out _).Should().BeFalse();
        leaseAt17.Should().NotBeNull();
        pair.Responder.Lease.Holder.Should().BeNull("the heavy lease expires at granted + 10 s");
    }

    [Fact]
    public async Task ResponderSessionHost_ResultAck_SavesResponderCopyWithSameOutcome()
    {
        await using var pair = await LoopbackPair.StartAsync();

        var run = await pair.RunAsync(pair.Request(ProfileKind.QuickCheck));
        var copy = await AsyncAssert.CompletesAsync(pair.Responder.Runs.WaitForAsync(r => r.Id == run.Id && r.Outcome.State != RunState.Running));

        copy.IsInitiator.Should().BeFalse();
        copy.Outcome.DisplayText.Should().Be(run.Outcome.DisplayText);
        copy.PeerId.Should().Be(pair.Initiator.Id);
        copy.StartedBy.Should().Be(new ReportedUser("a.lee", "HQ"));
        copy.Granted.Should().Equal(run.Granted);
        copy.Phases.Select(p => p.Kind).Should().Equal(PhaseKind.ConnectTime, PhaseKind.Latency);
        copy.Phases.Should().OnlyContain(p => p.State == PhaseState.Done);
    }

    [Fact]
    public async Task ResponderSessionHost_InitiatorStopAppClosing_ResponderCopyStoppedAppClosedAtInitiator()
    {
        var runner = new FakeTestRunner(TestKind.UdpEcho) { UntilCancelled = true };
        await using var pair = await LoopbackPair.StartAsync(RunCoordinatorTests.UntilCancelled(runner));
        var session = await pair.Initiator.Coordinator.StartAsync(pair.Request(ProfileKind.Latency), CancellationToken.None);
        await AsyncAssert.CompletesAsync(runner.FirstSecond);

        await pair.Initiator.Host.StopAsync(EngineStopReason.AppClosing, CancellationToken.None);
        var copy = await AsyncAssert.CompletesAsync(pair.Responder.Runs.WaitForAsync(r => r.Id == session.Id && r.Outcome.State != RunState.Running));

        copy.Outcome.DisplayText.Should().Be("Stopped: app closed at HQ · partial", "no ResultAck is needed (G7)");
        pair.Responder.Sessions.Count.Should().Be(0);
    }

    [Fact]
    public async Task ResponderSessionHost_HalfRefusedPhase_NextStartBeginsOnlyTheNextPhasesSession()
    {
        var echo = new FakeTestResponder(TestKind.UdpEcho);
        var options = new LoopbackOptions
        {
            Responders = [echo, new FakeTestResponder(TestKind.TcpThroughput), new FakeTestResponder(TestKind.TcpConnect), new FakeTestResponder(TestKind.PathMtu)],
        };
        await using var pair = await LoopbackPair.StartAsync(options);
        await using var connection = await pair.Initiator.DialTestAsync(pair.Responder);
        var run = RunId.New();
        var started = 0;
        pair.Responder.Responder.SessionStarted += (_, _) => Interlocked.Increment(ref started);

        // The phase's first spec is accepted, its second refused: the initiator abandons the phase and asks for the next one.
        var abandoned = SessionToken.FromBytes(Accept(await RequestAsync(connection, run, s_lightEcho, phase: PhaseKind.ThroughputForward)).SessionToken);
        await pair.Responder.Devices.SaveLinkSettingsAsync(LinkSettings.DefaultFor(pair.Initiator.Id) with { AllowThroughputFromPeer = false }, CancellationToken.None);
        Reject(await RequestAsync(connection, run, Throughput(), phase: PhaseKind.ThroughputForward));
        var next = SessionToken.FromBytes(Accept(await RequestAsync(connection, run, s_lightEcho, phase: PhaseKind.LatencyAfterLoad)).SessionToken);
        var abandonedArmed = pair.Responder.Sessions.TryGetArmed(abandoned, out _);
        await connection.SendAsync(MessageTypes.Start, new StartBody(), run, CancellationToken.None);
        await AsyncAssert.CompletesAsync(echo.Ended);

        abandonedArmed.Should().BeFalse("a TestRequest for another phase disarms what the abandoned phase left pending");
        echo.Sessions.Select(session => session.Armed.Token).Should().Equal([next], "Start begins only the session the initiator means to run (G4)");
        Volatile.Read(ref started).Should().Be(1);
    }

    [Fact]
    public async Task ResponderSessionHost_SessionExpiredBeforeStart_IsNeverServed()
    {
        var time = TestTimes.NewFakeTime();
        var echo = new FakeTestResponder(TestKind.UdpEcho);
        var options = new LoopbackOptions
        {
            Time = time,
            Responders = [echo, new FakeTestResponder(TestKind.TcpThroughput), new FakeTestResponder(TestKind.TcpConnect), new FakeTestResponder(TestKind.PathMtu)],
        };
        await using var pair = await LoopbackPair.StartAsync(options);
        await using var connection = await pair.Initiator.DialTestAsync(pair.Responder);
        var run = RunId.New();
        var started = 0;
        pair.Responder.Responder.SessionStarted += (_, _) => Interlocked.Increment(ref started);
        var token = SessionToken.FromBytes(Accept(await RequestAsync(connection, run, UdpEchoSpec.Default(TimeSpan.FromSeconds(5)))).SessionToken);

        // Granted 5 s: the never-started session expires at 15 s (granted + 10 s, P-12.1).
        time.Advance(TimeSpan.FromSeconds(16));
        await connection.SendAsync(MessageTypes.Start, new StartBody(), run, CancellationToken.None);
        Accept(await RequestAsync(connection, RunId.New(), s_lightEcho, preflight: true));
        var served = await Task.WhenAny(echo.Served, Task.Delay(TimeSpan.FromMilliseconds(200))) == echo.Served;

        pair.Responder.Sessions.TryGetArmed(token, out _).Should().BeFalse();
        served.Should().BeFalse("an expired session is never served, whatever Start arrives later");
        Volatile.Read(ref started).Should().Be(0, "SessionStarted would pause monitoring for nothing (PRP 14)");
    }

    [Fact]
    public async Task ResponderSessionHost_ConcurrentLightRequests_NeverArmMoreThanTheCap()
    {
        await using var pair = await LoopbackPair.StartAsync();
        var connections = new List<ControlConnection>();
        try
        {
            for (var i = 0; i < NetworkTesterDefaults.MaxControlConnections; i++)
            {
                connections.Add(await pair.Initiator.DialTestAsync(pair.Responder));
            }

            // Two requests on every connection at once: the connections' receive loops admit in parallel.
            var replies = await Task.WhenAll(connections.Select(async connection =>
            {
                var run = RunId.New();
                var body = RequestBody(s_lightEcho, ProfileKind.QuickCheck, PhaseKind.Latency, preflight: false);
                await connection.SendAsync(MessageTypes.TestRequest, body, run, CancellationToken.None);
                await connection.SendAsync(MessageTypes.TestRequest, body, run, CancellationToken.None);
                return new[] { await NextReplyAsync(connection), await NextReplyAsync(connection) };
            }));

            replies.SelectMany(r => r).Count(r => r.Type == MessageTypes.TestAccept)
                .Should().Be(NetworkTesterDefaults.MaxLightLatencySessions, "the cap is checked and taken in one step (P-9.4)");
            pair.Responder.Sessions.LightSessionCount.Should().Be(NetworkTesterDefaults.MaxLightLatencySessions);
        }
        finally
        {
            foreach (var connection in connections)
            {
                await connection.DisposeAsync();
            }
        }
    }

    [Fact]
    public async Task ResponderSessionHost_ResultAckStoppedAtBeyondTimeSpan_BadMessageAndCopyNotLeftRunning()
    {
        await using var pair = await LoopbackPair.StartAsync();
        await using var stream = (await RawTlsClient.ConnectAsync(pair.Initiator.Identity, pair.Responder.ControlPort))!;
        await RawFrames.WriteAsync(stream, RawFrames.Envelope(MessageTypes.Hello, RawTlsClient.Hello(pair.Initiator.Id.Value, HelloPurpose.Test), seq: 1));
        (await AsyncAssert.CompletesAsync(RawFrames.ReadAsync(stream)))!.Type.Should().Be(MessageTypes.HelloAck);
        var run = RunId.New();
        await RawFrames.WriteAsync(stream, MessageSerializer.Wrap(MessageTypes.TestRequest, RequestBody(s_lightEcho, ProfileKind.QuickCheck, PhaseKind.Latency, preflight: false), run, 2));
        (await NextFrameAsync(stream, MessageTypes.TestAccept)).Should().NotBeNull();
        var valid = MessageSerializer.Wrap(MessageTypes.ResultAck, new ResultAckBody(new OutcomeDto(RunState.Stopped, true, null, "a.lee", 1)), run, 3);
        var hostile = valid.Body.GetRawText().Replace("\"stoppedAtMs\":1", "\"stoppedAtMs\":9223372036854775807", StringComparison.Ordinal);
        hostile.Should().NotBe(valid.Body.GetRawText());
        using var document = JsonDocument.Parse(hostile);

        await RawFrames.WriteAsync(stream, valid with { Body = document.RootElement.Clone() });
        var error = await NextFrameAsync(stream, MessageTypes.Error);
        var copy = await AsyncAssert.CompletesAsync(pair.Responder.Runs.WaitForAsync(r => r.Id == run && r.Outcome.State != RunState.Running));

        MessageSerializer.Unwrap<ErrorBody>(error!).Code.Should().Be(ErrorCodes.BadMessage, "stoppedAtMs beyond what a TimeSpan holds is a bad body (P-3)");
        copy.Outcome.State.Should().Be(RunState.Failed, "the copy ends with this side's own outcome, never stuck Running");
    }

    [Fact]
    public async Task ResponderSessionHost_SameRunLightEchoBesideHeavyLease_Admitted()
    {
        await using var pair = await LoopbackPair.StartAsync();
        await using var connection = await pair.Initiator.DialTestAsync(pair.Responder);
        var run = RunId.New();

        var heavy = await RequestAsync(connection, run, Throughput(), ProfileKind.CommissionLink, PhaseKind.ThroughputForward);
        var echo = await RequestAsync(connection, run, UdpEchoSpec.UnderLoad(TimeSpan.FromSeconds(12)), ProfileKind.CommissionLink, PhaseKind.ThroughputForward);

        Accept(heavy).Heavy.Should().BeTrue();
        Accept(echo).Heavy.Should().BeFalse("the under-load echo is one light session beside the heavy one of the SAME run (G13)");
        pair.Responder.Lease.HeldBy.Should().Be(run);
        pair.Responder.Sessions.Count.Should().Be(2);
    }

    [Fact]
    public async Task ResponderSessionHost_OtherRunLightEchoBesideHeavyLease_StillAdmittedAsLight_OtherHeavyRefusedBusy()
    {
        await using var pair = await LoopbackPair.StartAsync();
        await using var heavyConnection = await pair.Initiator.DialTestAsync(pair.Responder);
        await using var otherConnection = await pair.Initiator.DialTestAsync(pair.Responder);
        var holder = RunId.New();
        Accept(await RequestAsync(heavyConnection, holder, Throughput(), ProfileKind.Throughput, PhaseKind.ThroughputForward)).Heavy.Should().BeTrue();

        var light = await RequestAsync(otherConnection, RunId.New(), s_lightEcho);
        var otherHeavy = await RequestAsync(otherConnection, RunId.New(), Throughput(), ProfileKind.Throughput, PhaseKind.ThroughputForward);

        Accept(light).Heavy.Should().BeFalse("a light session from another run is still admitted beside a heavy lease (P-9.4)");
        Reject(otherHeavy).Reason.Should().Be(TestRejectReason.Busy, "one heavy lease per device (P-9.2)");
        pair.Responder.Lease.HeldBy.Should().Be(holder);
    }

    private static async Task<Envelope?> NextFrameAsync(Stream stream, string type)
    {
        while (await AsyncAssert.CompletesAsync(RawFrames.ReadAsync(stream)) is { } envelope)
        {
            if (envelope.Type == type)
            {
                return envelope;
            }
        }

        return null;
    }

    private static async Task<Envelope> NextReplyAsync(ControlConnection connection)
    {
        while (await AsyncAssert.CompletesAsync(connection.ReceiveAsync(CancellationToken.None).AsTask()) is { } envelope)
        {
            if (envelope.Type is MessageTypes.TestAccept or MessageTypes.TestReject)
            {
                return envelope;
            }
        }

        throw new InvalidOperationException("The responder closed the connection.");
    }

    private static TestRequestBody RequestBody(TestSpec spec, ProfileKind profile, PhaseKind phase, bool preflight) =>
        new(phase, spec, profile, new RequestedByDto("a.lee", "HQ"), preflight, TestTimes.Start);

    private static async Task<Envelope> RequestAsync(
        ControlConnection connection, RunId run, TestSpec spec, ProfileKind profile = ProfileKind.QuickCheck, PhaseKind phase = PhaseKind.Latency, bool preflight = false)
    {
        await connection.SendAsync(MessageTypes.TestRequest, RequestBody(spec, profile, phase, preflight), run, CancellationToken.None);
        while (await AsyncAssert.CompletesAsync(connection.ReceiveAsync(CancellationToken.None).AsTask()) is { } envelope)
        {
            if (envelope.Type is MessageTypes.TestAccept or MessageTypes.TestReject)
            {
                return envelope;
            }
        }

        throw new InvalidOperationException("The responder closed the connection.");
    }

    private static TestAcceptBody Accept(Envelope reply)
    {
        reply.Type.Should().Be(MessageTypes.TestAccept);
        return MessageSerializer.Unwrap<TestAcceptBody>(reply);
    }

    private static TestRejectBody Reject(Envelope reply)
    {
        reply.Type.Should().Be(MessageTypes.TestReject);
        return MessageSerializer.Unwrap<TestRejectBody>(reply);
    }

    private static Run ServedHeavyRun(DeviceId initiator, DateTimeOffset started) => new()
    {
        Id = RunId.New(),
        PeerId = initiator,
        Profile = ProfileKind.Throughput,
        Plan = new RunPlan(ProfileKind.Throughput, [], TimeSpan.Zero, TotalIsApproximate: false, IsHeavy: true),
        Granted = [Throughput()],
        ProtocolVersion = ProtocolVersions.Max,
        StartedUtc = started,
        EndedUtc = started.AddSeconds(30),
        StartedBy = new ReportedUser("a.lee", "HQ"),
        Outcome = RunOutcome.Completed,
        Phases = [],
        IsInitiator = false,
    };
}

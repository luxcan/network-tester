using System.Collections.Concurrent;
using System.Net.Sockets;
using NetworkTester.Domain.Activity;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Control;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Persistence;
using NetworkTester.Engine.Runs;
using NetworkTester.Engine.Tests.Support.Fakes;
using NetworkTester.Engine.Tests.Support.Loopback;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Runs;

public sealed class RunCoordinatorTests
{
    [Fact]
    public async Task RunCoordinator_QuickCheckPlan_RunsPhasesInOrderOnOneConnection()
    {
        await using var pair = await LoopbackPair.StartAsync();
        var testConnections = 0;
        pair.Responder.Listener.AuthenticatedConnectionAccepted += (_, e) =>
        {
            if (e.Purpose == ControlPurposes.Test)
            {
                Interlocked.Increment(ref testConnections);
            }
        };

        var run = await pair.RunAsync(pair.Request(ProfileKind.QuickCheck));

        run.Outcome.Should().Be(RunOutcome.Completed);
        run.Phases.Select(p => p.Kind).Should().Equal(PhaseKind.Connecting, PhaseKind.ConnectTime, PhaseKind.Latency, PhaseKind.Saving);
        run.Phases.Should().OnlyContain(p => p.State == PhaseState.Done);
        run.Granted.Select(s => s.Kind).Should().Equal([TestKind.TcpConnect, TestKind.UdpEcho], "phases run in plan order");
        Volatile.Read(ref testConnections).Should().Be(1, "every phase of a run goes over ONE test connection (P-5)");
    }

    [Fact]
    public async Task RunCoordinator_ConcurrentSpecsInPhase_OneStartBeginsBoth()
    {
        var echo = new FakeTestResponder(TestKind.UdpEcho) { ServeFor = TimeSpan.FromMilliseconds(50) };
        var throughput = new FakeTestResponder(TestKind.TcpThroughput) { ServeFor = TimeSpan.FromMilliseconds(50) };
        var options = new LoopbackOptions
        {
            Responders = [echo, throughput, new FakeTestResponder(TestKind.TcpConnect), new FakeTestResponder(TestKind.PathMtu)],
            Runners = [.. Enum.GetValues<TestKind>().Select(k => new FakeTestRunner(k) { Seconds = 1 })],
        };
        await using var pair = await LoopbackPair.StartAsync(options);

        var run = await pair.RunAsync(Commission(pair));

        run.Outcome.State.Should().Be(RunState.Completed);
        run.Plan.Phases.Single(p => p.Kind == PhaseKind.ThroughputForward).Concurrent.Should().BeTrue();
        echo.Sessions.Should().HaveCount(4, "Latency, the echo beside each throughput direction and Latency after load");
        throughput.Sessions.Should().HaveCount(2);
        echo.Sessions.Select(s => s.Armed.Granted).OfType<UdpEchoSpec>().Count(e => e.MeasureUnderLoad).Should().Be(2);
        run.Phases.Should().OnlyContain(p => p.State == PhaseState.Done);
    }

    [Fact]
    public async Task RunCoordinator_NonConcurrentPhase_RunsSpecsInOrder()
    {
        var mtu = new FakeTestResponder(TestKind.PathMtu) { ServeFor = TimeSpan.FromMilliseconds(100) };
        var options = new LoopbackOptions
        {
            Responders = [mtu, new FakeTestResponder(TestKind.UdpEcho), new FakeTestResponder(TestKind.TcpThroughput), new FakeTestResponder(TestKind.TcpConnect)],
            Runners = [.. Enum.GetValues<TestKind>().Select(k => new FakeTestRunner(k) { Seconds = 1 })],
        };
        await using var pair = await LoopbackPair.StartAsync(options);

        var run = await pair.RunAsync(Commission(pair));

        run.Plan.Phases.Single(p => p.Kind == PhaseKind.FindMtu).Concurrent.Should().BeFalse();
        mtu.Events.Should().Equal(["start", "end", "start", "end"], "the second direction is requested only after the first one's Result");
        mtu.Sessions.Select(s => ((PathMtuSpec)s.Armed.Granted).Direction)
            .Should().Equal(TestDirection.InitiatorToResponder, TestDirection.ResponderToInitiator);
    }

    [Fact]
    public async Task RunCoordinator_PeerSendsStopAppClosing_RunEndsStoppedAppClosedAtPeerPartial()
    {
        var runner = new FakeTestRunner(TestKind.UdpEcho) { UntilCancelled = true };
        await using var pair = await LoopbackPair.StartAsync(UntilCancelled(runner));
        var session = await pair.Initiator.Coordinator.StartAsync(pair.Request(ProfileKind.Latency), CancellationToken.None);
        await AsyncAssert.CompletesAsync(runner.FirstSecond);

        await pair.Responder.Host.StopAsync(EngineStopReason.AppClosing, CancellationToken.None);
        var run = await AsyncAssert.CompletesAsync(session.Completion);

        run.Outcome.Should().Be(RunOutcome.StoppedAppClosed("Branch-02"));
        run.Outcome.IsPartial.Should().BeTrue();
        pair.Initiator.Runs.Chunks.Should().Contain(c => c.RunId == run.Id && c.Kind == SampleChunkKind.Intervals1s, "the partial is kept");
        pair.Initiator.Runs.Chunks.Should().Contain(c => c.RunId == run.Id && c.Kind == SampleChunkKind.Echo);
        var row = await AsyncAssert.CompletesAsync(pair.Initiator.Activity.WaitForAsync(e => e.Kind == ActivityKind.Test && e.RunId == run.Id));
        row.OutcomeText.Should().Be("Stopped: app closed at Branch-02 · partial");
        row.OutcomeTone.Should().Be(OutcomeTone.Warn);
    }

    [Fact]
    public async Task RunCoordinator_HeavyRun_AcquiresLeasesInAscendingDeviceIdOrder()
    {
        await using var pair = await LoopbackPair.StartAsync();
        var order = new ConcurrentQueue<DeviceId>();
        pair.Initiator.Lease.Acquired += (_, _) => order.Enqueue(pair.Initiator.Id);
        pair.Responder.Lease.Acquired += (_, _) => order.Enqueue(pair.Responder.Id);
        var lower = pair.Initiator.Id < pair.Responder.Id ? pair.Initiator.Id : pair.Responder.Id;

        // HQ → Branch-02, then Branch-02 → HQ: one of the two runs starts from the lower id, the other from the higher.
        var first = await pair.RunAsync(pair.Request(ProfileKind.Throughput));
        await WaitIdleAsync(pair.Responder);
        var firstOrder = order.ToArray();
        order.Clear();
        var back = await AsyncAssert.CompletesAsync(pair.Responder.Coordinator.StartAsync(
            new RunRequest(pair.Initiator.Id, ProfileKind.Throughput, null, null, null, new ReportedUser("r.singh", "Branch-02")), CancellationToken.None));
        var second = await AsyncAssert.CompletesAsync(back.Completion, TimeSpan.FromSeconds(20));
        var secondOrder = order.ToArray();

        first.Outcome.State.Should().Be(RunState.Completed);
        second.Outcome.State.Should().Be(RunState.Completed);
        firstOrder.Distinct().Should().HaveCount(2, "both devices' leases are taken");
        secondOrder.Distinct().Should().HaveCount(2);
        firstOrder[0].Should().Be(lower, "the lower DeviceId's lease is taken first (P-9.2)");
        secondOrder[0].Should().Be(lower);
    }

    [Fact]
    public async Task RunCoordinator_ServingHeavyTest_RefusesToStartHeavyRun()
    {
        var serving = new FakeTestResponder(TestKind.TcpThroughput) { UntilCancelled = true };
        var runner = new FakeTestRunner(TestKind.TcpThroughput) { UntilCancelled = true };
        var options = new LoopbackOptions
        {
            Runners = [runner, new FakeTestRunner(TestKind.UdpEcho), new FakeTestRunner(TestKind.TcpConnect), new FakeTestRunner(TestKind.PathMtu)],
            Responders = [serving, new FakeTestResponder(TestKind.UdpEcho), new FakeTestResponder(TestKind.TcpConnect), new FakeTestResponder(TestKind.PathMtu)],
        };
        await using var pair = await LoopbackPair.StartAsync(options);
        var running = await pair.Initiator.Coordinator.StartAsync(pair.Request(ProfileKind.Throughput), CancellationToken.None);
        await AsyncAssert.CompletesAsync(serving.Served);

        var start = () => pair.Responder.Coordinator.StartAsync(
            new RunRequest(pair.Initiator.Id, ProfileKind.Throughput, null, null, null, new ReportedUser("r.singh", "Branch-02")), CancellationToken.None);

        (await start.Should().ThrowAsync<InvalidOperationException>())
            .Which.Message.Should().StartWith("This device is serving a heavy test for a.lee (from HQ) until ");
        pair.Responder.Responder.ServingHeavy.Should().NotBeNull();
        await running.StopAsync("a.lee", CancellationToken.None);
    }

    [Fact]
    [Trait("Category", "Timing")]
    public async Task RunCoordinator_Stop_EndsWithinOneSecondAndKeepsPartial()
    {
        var time = TestTimes.NewFakeTime();
        var runner = new FakeTestRunner(TestKind.UdpEcho) { UntilCancelled = true };
        await using var pair = await LoopbackPair.StartAsync(UntilCancelled(runner, time));
        var session = await pair.Initiator.Coordinator.StartAsync(pair.Request(ProfileKind.Latency), CancellationToken.None);
        await AsyncAssert.CompletesAsync(runner.FirstSecond);
        time.Advance(TimeSpan.FromSeconds(14));

        var watch = System.Diagnostics.Stopwatch.StartNew();
        await session.StopAsync("a.lee", CancellationToken.None);
        var run = await AsyncAssert.CompletesAsync(session.Completion);
        watch.Stop();

        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(1.5), "Stop ends the run within 1 s (generous bound, PRP 22)");
        run.Outcome.State.Should().Be(RunState.Stopped);
        run.Outcome.IsPartial.Should().BeTrue();
        run.Outcome.DisplayText.Should().Be("Stopped by a.lee at 0:14 · partial");
        var copy = await AsyncAssert.CompletesAsync(pair.Responder.Runs.WaitForAsync(r => r.Id == run.Id && r.Outcome.State != RunState.Running));
        copy.Outcome.DisplayText.Should().Be("Stopped by a.lee at 0:14 · partial", "the responder saves the initiator's outcome (ResultAck)");
    }

    [Fact]
    public async Task RunCoordinator_PeerRejectsHeavyPhase_LightPhasesStillRun()
    {
        var options = new LoopbackOptions { Runners = [.. Enum.GetValues<TestKind>().Select(k => new FakeTestRunner(k) { Seconds = 1 })] };
        await using var pair = await LoopbackPair.StartAsync(options);
        await pair.Responder.Devices.SaveLinkSettingsAsync(LinkSettings.DefaultFor(pair.Initiator.Id) with { AllowThroughputFromPeer = false }, CancellationToken.None);

        var run = await pair.RunAsync(Commission(pair));

        var phases = run.Phases.ToDictionary(p => p.Kind);
        phases[PhaseKind.ThroughputForward].State.Should().Be(PhaseState.Failed);
        phases[PhaseKind.ThroughputForward].ValueText.Should().Be("Branch-02 does not allow throughput tests from HQ.");
        phases[PhaseKind.ThroughputReverse].State.Should().Be(PhaseState.NotRun, "later heavy phases are not run (§8 Q5)");
        phases[PhaseKind.LatencyAfterLoad].State.Should().Be(PhaseState.Done, "light phases still run");
        phases[PhaseKind.Latency].State.Should().Be(PhaseState.Done);
        run.Outcome.State.Should().Be(RunState.Completed);
    }

    [Fact]
    public async Task RunCoordinator_DialFails_RunFailedWithDialText()
    {
        // The initiator never dials a peer link here, so nothing marks Branch-02 "not running" before the run tries.
        await using var pair = await LoopbackPair.StartAsync(new LoopbackOptions { StartEngines = false, InitiatorDials = DialDirections.PeerToThis });
        await pair.Initiator.StartAsync();
        pair.Responder.ReleasePort();

        var session = await pair.Initiator.Coordinator.StartAsync(pair.Request(ProfileKind.QuickCheck), CancellationToken.None);
        var run = await AsyncAssert.CompletesAsync(session.Completion);

        run.Outcome.State.Should().Be(RunState.Failed);
        run.Outcome.DisplayText.Should().Be("Failed: Network Tester is not running there.");
        run.Phases[0].State.Should().Be(PhaseState.Failed);
        run.Phases.Skip(1).Where(p => p.Kind != PhaseKind.Saving).Should().OnlyContain(p => p.State == PhaseState.NotRun);
    }

    [Fact]
    public async Task RunCoordinator_BothEnds_RecordOneRunIdAndActivityRow()
    {
        await using var pair = await LoopbackPair.StartAsync();

        var run = await pair.RunAsync(pair.Request(ProfileKind.QuickCheck));
        var copy = await AsyncAssert.CompletesAsync(pair.Responder.Runs.WaitForAsync(r => r.Id == run.Id && r.Outcome.State != RunState.Running));
        var here = await AsyncAssert.CompletesAsync(pair.Initiator.Activity.WaitForAsync(e => e.Kind == ActivityKind.Test));
        var there = await AsyncAssert.CompletesAsync(pair.Responder.Activity.WaitForAsync(e => e.Kind == ActivityKind.Test));

        pair.Initiator.Runs.Runs.Should().ContainSingle().Which.IsInitiator.Should().BeTrue();
        pair.Responder.Runs.Runs.Should().ContainSingle().Which.IsInitiator.Should().BeFalse();
        copy.Id.Should().Be(run.Id);
        copy.Outcome.Should().Be(run.Outcome);
        pair.Initiator.Activity.Entries.Where(e => e.Kind == ActivityKind.Test).Should().ContainSingle();
        pair.Responder.Activity.Entries.Where(e => e.Kind == ActivityKind.Test).Should().ContainSingle();
        foreach (var row in new[] { here, there })
        {
            row.RunId.Should().Be(run.Id);
            row.EventText.Should().Be("Quick check");
            row.DevicesText.Should().Be("HQ ↔ Branch-02");
            row.StartedByText.Should().Be("a.lee on HQ");
            row.GrantedText.Should().Be("50 pps · 30 s");
            row.OutcomeText.Should().Be("Completed");
        }

        here.PeerId.Should().Be(pair.Responder.Id);
        there.PeerId.Should().Be(pair.Initiator.Id);
    }

    [Fact]
    public async Task RunCoordinator_SnapshotUpdates_AtMostOncePerSecond()
    {
        var time = TestTimes.NewFakeTime();
        var runner = new FakeTestRunner(TestKind.UdpEcho) { UntilCancelled = true, ReportsPerSecond = 10, RealSecond = TimeSpan.FromMilliseconds(50) };
        await using var pair = await LoopbackPair.StartAsync(UntilCancelled(runner, time));
        var session = await pair.Initiator.Coordinator.StartAsync(pair.Request(ProfileKind.Latency), CancellationToken.None);
        var updates = 0;
        session.Updated += (_, _) => Interlocked.Increment(ref updates);
        await AsyncAssert.CompletesAsync(runner.FirstSecond);
        var before = Volatile.Read(ref updates);

        time.Advance(TimeSpan.FromSeconds(1));
        var after = Volatile.Read(ref updates);

        before.Should().Be(0, "10 samples within a second publish nothing until the 1 s tick");
        after.Should().Be(1, "one Updated per second, however many samples arrived");
        // RttSeconds is not asserted here: FirstSecond fires when the runner REPORTS, before the pump has taken the sample
        // (seen once in 20 runs). Live seconds are asserted in RunQueries_StoredRun_SnapshotEqualsLastLiveSnapshot.
        session.Current.IsLive.Should().BeTrue();
        await session.StopAsync("a.lee", CancellationToken.None);
    }

    [Fact]
    public async Task RunCoordinator_Preflight_ReturnsGrantsAndReasonsWithoutLoad()
    {
        var settings = new Dictionary<string, string> { [SettingKeys.LimitsMaxThroughputMbps] = "600" };
        await using var pair = await LoopbackPair.StartAsync(new LoopbackOptions { ResponderSettings = settings });
        await pair.Initiator.Devices.SaveLinkSettingsAsync(LinkSettings.DefaultFor(pair.Responder.Id) with { LinkSpeedMbps = 1000 }, CancellationToken.None);
        await pair.Responder.Devices.SaveLinkSettingsAsync(LinkSettings.DefaultFor(pair.Initiator.Id) with { LinkSpeedMbps = 1000 }, CancellationToken.None);

        var preflight = await AsyncAssert.CompletesAsync(pair.Initiator.Coordinator.PreflightAsync(pair.Request(ProfileKind.Throughput, rateMbps: 800), CancellationToken.None));

        preflight.Failure.Should().BeNull();
        preflight.Grants.Should().HaveCount(2);
        preflight.Grants.Should().OnlyContain(g => g.Reject == null && ((TcpThroughputSpec)g.Granted!).RateMbps == 600);
        preflight.Grants[0].Reasons.Should().Equal("Branch-02 allows at most 600 Mbit/s, so the test runs at that.");
        preflight.CanStart.Should().BeTrue();
        pair.Responder.Sessions.Count.Should().Be(0, "a preflight arms nothing");
        pair.Responder.Runs.Runs.Should().BeEmpty("a preflight records nothing");
        pair.Responder.Lease.Holder.Should().BeNull("a preflight takes no lease");
    }

    [Fact]
    public async Task RunCoordinator_RunnerThrows_ThatPhaseFailsAndLaterPhasesRun()
    {
        var options = new LoopbackOptions
        {
            Runners = [new FakeTestRunner(TestKind.TcpConnect) { FailWith = new SocketException((int)SocketError.ConnectionReset) },
                new FakeTestRunner(TestKind.UdpEcho), new FakeTestRunner(TestKind.TcpThroughput), new FakeTestRunner(TestKind.PathMtu)],
        };
        await using var pair = await LoopbackPair.StartAsync(options);

        var run = await pair.RunAsync(pair.Request(ProfileKind.QuickCheck));

        var phases = run.Phases.ToDictionary(p => p.Kind);
        phases[PhaseKind.ConnectTime].State.Should().Be(PhaseState.Failed, "a runner fault fails its own test");
        phases[PhaseKind.Latency].State.Should().Be(PhaseState.Done, "the run goes on to the next phase");
        run.Outcome.Should().Be(RunOutcome.Completed, "never \"Network Tester hit an internal error.\"");
        pair.Initiator.Logs.Lines.Should().Contain(m => m.Contains("the TcpConnect runner failed: SocketException", StringComparison.Ordinal));
    }

    [Fact]
    public async Task RunCoordinator_PeerNeverAnswersTestRequest_RunFailedWithNoAnswerText()
    {
        await using var pair = await LoopbackPair.StartAsync();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        pair.Responder.Devices.LinkSettingsGate = gate.Task;
        try
        {
            var run = await pair.RunAsync(pair.Request(ProfileKind.QuickCheck));

            run.Outcome.DisplayText.Should().Be("Failed: Branch-02 did not answer the test request.", "a silent peer is not an internal error");
            var phases = run.Phases.ToDictionary(p => p.Kind);
            phases[PhaseKind.ConnectTime].State.Should().Be(PhaseState.Failed);
            phases[PhaseKind.ConnectTime].ValueText.Should().Be("Branch-02 did not answer the test request.");
            phases[PhaseKind.Latency].State.Should().Be(PhaseState.NotRun, "no later reply on that connection could be matched to its request");
        }
        finally
        {
            pair.Responder.Devices.LinkSettingsGate = null;
            gate.TrySetResult();
        }
    }

    internal static RunRequest Commission(LoopbackPair pair) =>
        new(pair.Responder.Id, ProfileKind.CommissionLink, TimeSpan.FromMinutes(1), 10, TimeSpan.FromSeconds(5), new ReportedUser("a.lee", "HQ"));

    /// <summary>The echo runner given, and responders of every kind (the echo one serving until it is stopped).</summary>
    internal static LoopbackOptions UntilCancelled(FakeTestRunner echoRunner, TimeProvider? time = null) => new()
    {
        Time = time ?? TimeProvider.System,
        Runners = [echoRunner, new FakeTestRunner(TestKind.TcpConnect), new FakeTestRunner(TestKind.TcpThroughput), new FakeTestRunner(TestKind.PathMtu)],
        Responders = [.. Enum.GetValues<TestKind>().Select(k => new FakeTestResponder(k) { UntilCancelled = k == TestKind.UdpEcho })],
    };

    /// <summary>Completes when no run is active on <paramref name="engine"/> (its leases are released before that).</summary>
    internal static Task WaitIdleAsync(LoopbackEngine engine)
    {
        var registry = engine.Get<RunRegistry>();
        var idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        registry.BecameIdle += (_, _) => idle.TrySetResult();
        if (registry.IsIdle)
        {
            idle.TrySetResult();
        }

        return AsyncAssert.CompletesAsync(idle.Task);
    }
}

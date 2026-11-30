using System.Collections.Concurrent;
using NetworkTester.Domain.Badges;
using NetworkTester.Domain.Clock;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Runs;
using NetworkTester.Engine.Tests.Runs;
using NetworkTester.Engine.Tests.Support.Fakes;
using NetworkTester.Engine.Tests.Support.Loopback;
using NetworkTester.Engine.Timing;
using NetworkTester.Protocol.Messages;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Clock;

/// <summary>PRP 12 in a run: time steps, the clock statuses stored with the run, and the responder's clock anchors.</summary>
public sealed class RunClockTests
{
    [Fact]
    public async Task RunCoordinator_TimeStepDuringRun_StoresStepAndSetsBadgeInput()
    {
        // Fake time: the clock loop only observes when the test moves time, so the one step below is the only one.
        var time = TestTimes.NewFakeTime();
        var runner = new FakeTestRunner(TestKind.UdpEcho) { UntilCancelled = true };
        await using var pair = await LoopbackPair.StartAsync(RunCoordinatorTests.UntilCancelled(runner, time));
        var session = await pair.Initiator.Coordinator.StartAsync(pair.Request(ProfileKind.Latency), CancellationToken.None);
        await AsyncAssert.CompletesAsync(runner.FirstSecond);
        var monotonic = pair.Initiator.Get<IMonotonicClock>().NowNs();

        pair.Initiator.Clock.ObserveClock(time.GetUtcNow(), monotonic);
        pair.Initiator.Clock.ObserveClock(time.GetUtcNow() + TimeSpan.FromSeconds(2), monotonic);
        await session.StopAsync("a.lee", CancellationToken.None);
        var run = await AsyncAssert.CompletesAsync(session.Completion);

        run.TimeSteps.Should().ContainSingle().Which.StepMs.Should().BeApproximately(2_000, 0.001);
        run.Badges.Should().Contain(b => b.Kind == BadgeKind.TimeStep && b.Level == Level.Red && b.Text == "Clock stepped during the run");
        run.LocalClock!.Kind.Should().Be(ClockStatusKind.OutOfSync, "a step not yet followed by a good check");
        run.PeerClock.Should().NotBeNull();
        var stored = await AsyncAssert.CompletesAsync(pair.Initiator.Runs.WaitForAsync(r => r.Id == run.Id && r.Outcome.State != RunState.Running));
        stored.TimeSteps.Should().ContainSingle();
    }

    [Fact]
    public async Task RunCoordinator_SavedRun_CarriesBothClockStatuses()
    {
        await using var pair = await LoopbackPair.StartAsync(new LoopbackOptions
        {
            Runners = [.. Enum.GetValues<TestKind>().Select(k => new FakeTestRunner(k) { Seconds = 1 })],
        });
        await AsyncAssert.CompletesAsync(WaitForCheckAsync(pair.Initiator));

        var run = await pair.RunAsync(pair.Request(ProfileKind.QuickCheck));

        run.LocalClock.Should().NotBeNull();
        run.LocalClock!.Kind.Should().Be(ClockStatusKind.Unverified, "the fake time server never answers in a loopback test");
        run.PeerClock.Should().NotBeNull();
        run.TimeSteps.Should().BeEmpty();
        run.Badges.Should().NotContain(b => b.Kind == BadgeKind.TimeStep);
    }

    [Fact]
    public async Task ResponderSession_EveryProgress_CarriesClockAnchor()
    {
        var runner = new ProgressReadingRunner();
        var options = new LoopbackOptions
        {
            Runners = [runner, .. Enum.GetValues<TestKind>().Where(k => k != TestKind.UdpEcho).Select(k => new FakeTestRunner(k))],
            Responders = [new ProgressSendingResponder(), .. Enum.GetValues<TestKind>().Where(k => k != TestKind.UdpEcho).Select(k => new FakeTestResponder(k))],
        };
        await using var pair = await LoopbackPair.StartAsync(options);

        await pair.RunAsync(pair.Request(ProfileKind.Latency));

        runner.Seen.Should().HaveCount(ProgressSendingResponder.Frames);
        runner.Seen.Should().AllSatisfy(p => p.ClockAnchor.Should().NotBeNull());
        var anchors = runner.Seen.Select(p => p.ClockAnchor!).ToList();
        anchors.Select(a => a.MonotonicNs).Should().BeInAscendingOrder();
        var wall = NetworkTester.Engine.Clock.NtpTimestamp.ToUnixNs(TimeProvider.System.GetUtcNow());
        anchors.Should().AllSatisfy(a => Math.Abs(wall - a.WallUtcNs).Should().BeLessThan(60_000_000_000L, "the responder's wall clock in ns since 1970"));
    }

    private static async Task WaitForCheckAsync(LoopbackEngine engine)
    {
        while (engine.Clock.Details.CheckedUtc is null)
        {
            await Task.Delay(10);
        }
    }

    /// <summary>An echo responder that sends a few Progress frames with no anchor of its own, then reports.</summary>
    private sealed class ProgressSendingResponder : ITestResponder
    {
        public const int Frames = 3;

        public TestKind Kind => TestKind.UdpEcho;

        public async Task<ResponderReport> ServeAsync(TestSpec granted, IResponderSession session, CancellationToken ct)
        {
            for (var second = 0; second < Frames; second++)
            {
                await session.SendProgressAsync(new ProgressBody(second), ct);
                await Task.Delay(5, ct);
            }

            return new ResponderReport(Kind, 0, [], [], session.Armed.HighestSeq, null, null, [], null, [], null);
        }
    }

    /// <summary>An echo runner that reads the responder's Progress frames until the expected number came.</summary>
    private sealed class ProgressReadingRunner : ITestRunner
    {
        public TestKind Kind => TestKind.UdpEcho;

        public ConcurrentQueue<ProgressBody> Seen { get; } = new();

        public async Task<TestRunnerOutput> RunAsync(TestSpec granted, ITestSession session, IProgress<RunSample> progress, CancellationToken ct)
        {
            while (Seen.Count < ProgressSendingResponder.Frames && await session.NextPeerProgressAsync(ct) is { } body)
            {
                Seen.Enqueue(body);
            }

            return new NoOutput();
        }

        private sealed record NoOutput : TestRunnerOutput
        {
            public override TestKind Kind => TestKind.UdpEcho;

            public override RunSummary ApplyTo(RunSummary summary, ResponderReport? peer) => summary;
        }
    }
}

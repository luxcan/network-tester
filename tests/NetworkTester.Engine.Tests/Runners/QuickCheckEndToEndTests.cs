using System.Diagnostics;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Engine.Runs;
using NetworkTester.Engine.Tests.Support.Loopback;
using NetworkTester.Engine.Tests.Timing;
using NetworkTester.Tests.Shared;
using Xunit.Abstractions;

namespace NetworkTester.Engine.Tests.Runners;

/// <summary>Two in-process engines with the REAL echo and connect plug-ins (no fakes), through PRP 08's coordinator.</summary>
[Collection(MeasurementModeCollection.Name)]
public sealed class QuickCheckEndToEndTests(ITestOutputHelper output)
{
    [Fact]
    [Trait("Category", "Timing")]
    public async Task QuickCheck_TwoLoopbackEngines_BothStoreRunWithLatencyAndConnect()
    {
        await using var pair = await LoopbackPair.StartAsync(new LoopbackOptions { Runners = [], Responders = [] });

        var session = await AsyncAssert.CompletesAsync(pair.Initiator.Coordinator.StartAsync(pair.Request(ProfileKind.QuickCheck), CancellationToken.None));
        var run = await AsyncAssert.CompletesAsync(session.Completion, TimeSpan.FromSeconds(90));

        output.WriteLine($"{run.Outcome.DisplayText}; phases {string.Join(", ", run.Phases.Select(p => p.Kind + ":" + p.State))}");
        run.Outcome.State.Should().Be(RunState.Completed);
        run.Summary.Latency.Should().NotBeNull();
        run.Summary.Connect.Should().NotBeNull();
        run.Summary.Connect!.Completed.Should().Be(10);
        var latency = run.Summary.Latency!;
        latency.NoEchoes.Should().BeFalse();
        (latency.SmallLoss.Sent + latency.LargeLoss!.Sent + latency.WarmupSent).Should().Be(1_500, "30 s at 50 pps");
        latency.LargeLoss.Sent.Should().Be(150, "every 10th probe is large");
        latency.SmallLoss.LostForward.Should().Be(0, "the responder's Result reached the analyser");
        var echoProbes = pair.Initiator.Runs.Chunks.Where(c => c.RunId == run.Id && c.Kind == SampleChunkKind.Echo).Sum(c => c.Count);
        echoProbes.Should().Be(1_500, "every probe is stored once");
        pair.Initiator.Runs.Chunks.Should().Contain(c => c.RunId == run.Id && c.Kind == SampleChunkKind.Connect);
        var copy = await AsyncAssert.CompletesAsync(pair.Responder.Runs.WaitForAsync(r => r.Id == run.Id && r.Outcome.State == RunState.Completed));
        copy.IsInitiator.Should().BeFalse("both ends store the run");
    }

    [Fact]
    [Trait("Category", "Timing")]
    public async Task Latency_StopAfterFiveSeconds_BothEndsStoppedPartialWithinOneSecond()
    {
        await using var pair = await LoopbackPair.StartAsync(new LoopbackOptions { Runners = [], Responders = [] });
        var session = await AsyncAssert.CompletesAsync(pair.Initiator.Coordinator.StartAsync(pair.Request(ProfileKind.Latency), CancellationToken.None));
        await AsyncAssert.CompletesAsync(WaitForEchoSecondsAsync(session, 5), TimeSpan.FromSeconds(30));

        var watch = Stopwatch.StartNew();
        await session.StopAsync("a.lee", CancellationToken.None);
        var run = await AsyncAssert.CompletesAsync(session.Completion);
        var initiatorSaved = watch.Elapsed;
        var copy = await AsyncAssert.CompletesAsync(pair.Responder.Runs.WaitForAsync(r => r.Id == session.Id && r.Outcome.State != RunState.Running));
        var responderSaved = watch.Elapsed;

        output.WriteLine($"Stop to saved: initiator {initiatorSaved.TotalMilliseconds:0} ms, responder {responderSaved.TotalMilliseconds:0} ms");
        initiatorSaved.Should().BeLessThan(TimeSpan.FromSeconds(1), "Stop ends both ends within 1 s (FEATURES 2.3.0)");
        responderSaved.Should().BeLessThan(TimeSpan.FromSeconds(1), "the responder's copy is closed within 1 s of Stop too");
        run.Outcome.State.Should().Be(RunState.Stopped);
        run.Outcome.IsPartial.Should().BeTrue();
        run.Summary.Latency.Should().NotBeNull("the partial echo result is kept");
        copy.Outcome.State.Should().Be(RunState.Stopped);
        copy.Outcome.IsPartial.Should().BeTrue();
    }

    private static async Task WaitForEchoSecondsAsync(IRunSession session, int seconds)
    {
        while (session.Current.RttSeconds.Count < seconds)
        {
            await Task.Delay(100);
        }
    }
}

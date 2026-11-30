using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Tests.Support.Fakes;
using NetworkTester.Engine.Tests.Support.Loopback;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Sessions;

/// <summary>The responder samples its host from a run's first TestRequest to its ResultAck (PRP 13 task 9, §8 Q2).</summary>
public sealed class ResponderHostMetricsTests
{
    [Fact]
    public async Task FirstTestRequestOfRun_StartsSampling_StopsAtResultAck()
    {
        var options = new LoopbackOptions
        {
            Runners = [.. Enum.GetValues<TestKind>().Select(k => new FakeTestRunner(k) { RealSecond = TimeSpan.FromSeconds(1), Seconds = 3 })],
        };
        await using var pair = await LoopbackPair.StartAsync(options);
        var source = pair.Responder.HostMetrics;
        source.Described.Should().BeEmpty("nothing is sampled before a run");

        var run = await pair.RunAsync(pair.Request(ProfileKind.QuickCheck));

        source.Described.Should().ContainSingle("one route description per run, at its first TestRequest, towards the initiator")
            .Which.ToString().Should().Be("127.0.0.1");
        var copy = await AsyncAssert.CompletesAsync(WaitForOutcomeAsync(pair, run.Id));
        copy.Summary.Host.Should().NotBeNull("the responder keeps its own series");
        copy.Summary.Host!.Local.DeviceName.Should().Be("Branch-02");
        copy.Summary.Host.Peer.Should().BeNull("§8 Q2: the responder stores its own series only");
        var chunks = new List<SampleChunk>();
        await foreach (var chunk in pair.Responder.Runs.ReadChunksAsync(run.Id, SampleChunkKind.HostMetricsLocal, CancellationToken.None))
        {
            chunks.Add(chunk);
        }

        chunks.Should().NotBeEmpty();
        var afterAck = source.Samples;
        await Task.Delay(TimeSpan.FromSeconds(1.5));
        source.Samples.Should().Be(afterAck, "sampling stopped at ResultAck");
    }

    private static async Task<Run> WaitForOutcomeAsync(LoopbackPair pair, RunId id)
    {
        while (true)
        {
            if (await pair.Responder.Runs.GetAsync(id, CancellationToken.None) is { Outcome.State: not RunState.Running } stored)
            {
                return stored;
            }

            await Task.Delay(20);
        }
    }
}

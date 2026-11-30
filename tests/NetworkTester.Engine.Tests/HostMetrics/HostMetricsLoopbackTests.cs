using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Tests.Support.Fakes;
using NetworkTester.Engine.Tests.Support.Loopback;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.HostMetrics;

/// <summary>Both ends sample their host once a second during a real-time run (PRP 13), with scripted host sources.</summary>
public sealed class HostMetricsLoopbackTests
{
    [Fact]
    public async Task Run_PeerProgressHost_StoredAsPeerChunkAndInSnapshot()
    {
        await using var pair = await LoopbackPair.StartAsync(SlowRun());
        pair.Responder.HostMetrics.Next = pair.Responder.HostMetrics.Next with { BusiestCorePct = 61 };

        var session = await AsyncAssert.CompletesAsync(pair.Initiator.Coordinator.StartAsync(pair.Request(ProfileKind.QuickCheck), CancellationToken.None));
        var run = await AsyncAssert.CompletesAsync(session.Completion, TimeSpan.FromSeconds(30));

        var live = session.Current;
        live.LocalHost.Should().NotBeEmpty();
        live.PeerHost.Should().NotBeEmpty();
        live.PeerHost.Should().OnlyContain(
            s => s.BusiestCorePct == 61 && s.PacingCpuPct == 0, "the peer's samples arrive in Progress.host, with its sampler's pacing figure (no pacing thread: 0)");
        (await Kinds(pair.Initiator, run.Id)).Should().Contain([SampleChunkKind.HostMetricsLocal, SampleChunkKind.HostMetricsPeer]);
        var stored = await pair.Initiator.Queries.LoadSnapshotAsync(run.Id, CancellationToken.None);
        stored!.LocalHost.Should().Equal(live.LocalHost, "IRunQueries returns the same series as the live run");
        stored.PeerHost.Should().Equal(live.PeerHost);
        run.Summary.Host.Should().NotBeNull();
        run.Summary.Host!.Local.DeviceName.Should().Be("HQ");
        run.Summary.Host.Peer!.DeviceName.Should().Be("Branch-02");
        run.Summary.Host.Peer.MaxBusiestCorePct.Should().Be(61);
        run.Summary.Host.Local.NicName.Should().Be("Ethernet");
    }

    [Fact]
    [Trait("Category", "Timing")]
    public async Task QuickCheck_TwoEngines_HostSecondsHaveLocalAndPeer()
    {
        await using var pair = await LoopbackPair.StartAsync(SlowRun());
        var started = TimeProvider.System.GetTimestamp();

        var run = await pair.RunAsync(pair.Request(ProfileKind.QuickCheck));
        var seconds = (int)TimeProvider.System.GetElapsedTime(started).TotalSeconds;

        var snapshot = await pair.Initiator.Queries.LoadSnapshotAsync(run.Id, CancellationToken.None);
        snapshot!.LocalHost.Count.Should().BeInRange(seconds - 2, seconds + 1, "one local sample a second for the whole run");
        snapshot.PeerHost.Count.Should().BeInRange(snapshot.LocalHost.Count - 2, snapshot.LocalHost.Count + 1, "the peer's samples arrive every second (±1)");
        snapshot.LocalHost.Select(s => s.UtcTicks).Should().BeInAscendingOrder();
        pair.Initiator.HostMetrics.Described.Should().ContainSingle("the route is described once per run");
    }

    [Fact]
    public async Task Run_PeerSendsImplausibleHost_Ignored()
    {
        await using var pair = await LoopbackPair.StartAsync(SlowRun());
        pair.Responder.HostMetrics.Next = pair.Responder.HostMetrics.Next with { CpuTotalPct = 250 };

        var run = await pair.RunAsync(pair.Request(ProfileKind.QuickCheck));

        run.Summary.Host!.Peer.Should().BeNull("a frame from the wire is hostile: 250 % CPU is not a reading");
    }

    private static LoopbackOptions SlowRun() => new()
    {
        Runners = [.. Enum.GetValues<TestKind>().Select(k => new FakeTestRunner(k) { RealSecond = TimeSpan.FromSeconds(1), Seconds = 3 })],
    };

    private static async Task<List<SampleChunkKind>> Kinds(LoopbackEngine engine, RunId run)
    {
        var kinds = new List<SampleChunkKind>();
        foreach (var kind in Enum.GetValues<SampleChunkKind>())
        {
            await foreach (var chunk in engine.Runs.ReadChunksAsync(run, kind, CancellationToken.None))
            {
                kinds.Add(chunk.Kind);
            }
        }

        return kinds;
    }
}

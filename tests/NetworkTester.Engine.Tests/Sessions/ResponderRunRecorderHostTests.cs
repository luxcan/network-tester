using Microsoft.Extensions.Logging.Abstractions;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.HostMetrics;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Runs;
using NetworkTester.Engine.Sessions;
using NetworkTester.Engine.Tests.Support.Fakes;
using NetworkTester.Protocol.Messages;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Sessions;

/// <summary>The responder copy's host series when sampling stopped at a dead-man and started again (PRP 13 Deviation 6).</summary>
public sealed class ResponderRunRecorderHostTests
{
    [Fact]
    public async Task AddHost_SamplingRestartedAfterDeadMan_StoresEverySecondOnce()
    {
        var time = TestTimes.NewFakeTime();
        var store = new InMemoryRunStore();
        using var recorder = new ResponderRunRecorder(store, new FakeActivityLog(), time, NullLogger<ResponderRunRecorder>.Instance);
        var runId = RunId.New();
        var spec = UdpEchoSpec.Default(TimeSpan.FromSeconds(10));
        var request = new TestRequestBody(PhaseKind.Latency, spec, ProfileKind.QuickCheck, new RequestedByDto("a.lee", "HQ"), Preflight: false, time.GetUtcNow());
        await recorder.AddTestAsync(runId, request, spec, DeviceId.New(), "HQ", "Branch-02", 1, CancellationToken.None);
        var series = Enumerable.Range(1, 5).Select(i => Second(time, i, busiest: i == 5 ? 97 : 30)).ToList();

        await recorder.AddHostAsync(runId, series[..2], CancellationToken.None);
        await recorder.AddHostAsync(runId, series[..1], CancellationToken.None);
        await recorder.AddHostAsync(runId, series, CancellationToken.None);
        await recorder.SaveOutcomeAsync(runId, RunOutcome.Completed, CancellationToken.None);

        var stored = store.Chunks.Where(c => c.RunId == runId && c.Kind == SampleChunkKind.HostMetricsLocal)
            .SelectMany(c => SampleChunkCodec.DecodeHostMetrics(c.Payload)).ToList();
        stored.Select(s => s.UtcTicks).Should().Equal(series.Select(s => s.UtcTicks), "both segments, every second exactly once");
        var copy = await store.GetAsync(runId, CancellationToken.None);
        copy!.Summary.Host!.Local.MaxBusiestCorePct.Should().Be(97, "the summary covers the seconds after the restart too");
    }

    private static HostMetricsSample Second(TimeProvider time, int second, double busiest) => new FakeHostMetricsSource(time).Next with
    {
        UtcTicks = time.GetUtcNow().AddSeconds(second).UtcTicks,
        BusiestCorePct = busiest,
    };
}

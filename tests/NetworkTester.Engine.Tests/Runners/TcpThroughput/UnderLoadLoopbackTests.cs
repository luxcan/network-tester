using NetworkTester.Domain.Latency;
using NetworkTester.Domain.Specs;
using NetworkTester.Domain.Throughput;
using NetworkTester.Engine.Runs;
using NetworkTester.Engine.Tests.Support.Echo;
using NetworkTester.Engine.Tests.Support.Impairment;
using NetworkTester.Engine.Tests.Support.Throughput;
using NetworkTester.Engine.Tests.Timing;
using Xunit.Abstractions;

namespace NetworkTester.Engine.Tests.Runners.TcpThroughput;

/// <summary>Latency under load (M-13.1): the real echo runner beside the real throughput runner, sharing one load context.</summary>
[Collection(MeasurementModeCollection.Name)]
public sealed class UnderLoadLoopbackTests(ITestOutputHelper output)
{
    private static readonly TimeSpan s_late = TimeSpan.FromMilliseconds(500);

    [Fact]
    [Trait("Category", "Timing")]
    public async Task CommissionPhase_EchoSamplesDuringLoadTaggedWithDirection()
    {
        await using var echo = await EchoLoopback.StartAsync(proxy: false);
        await using var throughput = ThroughputLoopback.Start();
        var load = new LoadContext();

        var (echoRun, _) = await LoadedPhaseAsync(echo, throughput, TestDirection.InitiatorToResponder, load);

        var span = load.Spans.Should().ContainSingle().Which;
        span.Direction.Should().Be(TestDirection.InitiatorToResponder);
        var samples = echoRun.Output.Samples;
        var tagged = samples.Where(s => s.LoadDirection == TestDirection.InitiatorToResponder).ToList();
        output.WriteLine($"{samples.Length} probes, {tagged.Count} tagged; span {(span.ToNs - span.FromNs) / 1e9:0.00} s");
        tagged.Should().HaveCountGreaterThan(40, "about 3 s at 20 pps run inside the loaded span");
        tagged.Should().OnlyContain(s => s.SendNs >= span.FromNs && s.SendNs <= span.ToNs);
        samples.Where(s => s.SendNs < span.FromNs).Should().HaveCountGreaterThan(20, "the 2 s warm-up is probed too")
            .And.OnlyContain(s => s.LoadDirection == null, "the omit seconds are untagged (G12)");
    }

    [Fact]
    [Trait("Category", "Timing")]
    public async Task ImpairmentDelayDuringLoad_IncreaseReflectedInLoadedLatencySummary()
    {
        await using var echo = await EchoLoopback.StartAsync(proxy: true);
        await using var throughput = ThroughputLoopback.Start();
        var idleRun = await echo.RunAsync(UdpEchoSpec.UnderLoad(TimeSpan.FromSeconds(3)) with { MeasureUnderLoad = false, LateThreshold = s_late });
        var idle = new LatencyAnalyzer().Analyze(idleRun.Output.ToRaw(idleRun.Report));

        // The proxy adds 50 ms on the forward path only while HQ → Branch-02 is loaded (from its omit boundary on).
        var forwardLoad = new DelayWhileLoaded(echo.Proxy!, TimeSpan.FromMilliseconds(50));
        var (forwardRun, _) = await LoadedPhaseAsync(echo, throughput, TestDirection.InitiatorToResponder, forwardLoad);
        var (reverseRun, _) = await LoadedPhaseAsync(echo, throughput, TestDirection.ResponderToInitiator, new LoadContext());

        var summary = LoadedLatencySummary.Compute(
            idle, forwardRun.Output.ToRaw(forwardRun.Report), reverseRun.Output.ToRaw(reverseRun.Report), null);

        output.WriteLine($"idle p50 {summary.IdleP50Ms:0.000} ms; forward +{summary.ForwardIncreaseMs:0.000} ms; reverse +{summary.ReverseIncreaseMs:0.000} ms");
        summary.ForwardIncreaseMs.Should().BeApproximately(50, 15, "the delay applied only during the loaded span shows as the increase");
        summary.ForwardGrade.Should().Be(Domain.Verdicts.BufferbloatGrade.Fair);
        summary.ReverseIncreaseMs.Should().BeApproximately(0, 10, "the other direction was not delayed");
    }

    private static async Task<(EchoLoopback.EchoRun Echo, ThroughputRun Throughput)> LoadedPhaseAsync(
        EchoLoopback echo, ThroughputLoopback throughput, TestDirection direction, ILoadContext load)
    {
        // One concurrent phase: the 20 pps 72 B echo for warm-up + duration beside the throughput direction (PRP 02 planner shape).
        var spec = ThroughputLoopback.Spec(direction, rateMbps: 10, seconds: 3, omitSeconds: 2);
        var echoSpec = UdpEchoSpec.UnderLoad(spec.Omit + spec.DurationPerDirection) with { LateThreshold = s_late };
        var echoing = echo.RunAsync(echoSpec, load: load);
        var loading = throughput.RunAsync(spec, load: load);
        await Task.WhenAll(echoing, loading);
        return (await echoing, await loading);
    }

    /// <summary>A load context that switches the proxy's forward delay on with the forward load and off when it ends.</summary>
    private sealed class DelayWhileLoaded(ImpairmentProxy proxy, TimeSpan delay) : ILoadContext
    {
        private readonly LoadContext _inner = new();

        public TestDirection? CurrentLoad => _inner.CurrentLoad;

        public IReadOnlyList<LoadedSpan> Spans => _inner.Spans;

        public void MarkLoaded(TestDirection direction, long fromNs)
        {
            if (direction == TestDirection.InitiatorToResponder)
            {
                proxy.Update(ImpairmentDirection.Forward, new ImpairmentProfile { Delay = delay });
            }

            _inner.MarkLoaded(direction, fromNs);
        }

        public void MarkIdle(long atNs)
        {
            _inner.MarkIdle(atNs);
            proxy.Update(ImpairmentDirection.Forward, ImpairmentProfile.Clean);
        }
    }
}

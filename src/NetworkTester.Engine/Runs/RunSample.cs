using NetworkTester.Domain.HostMetrics;
using NetworkTester.Domain.Latency;
using NetworkTester.Domain.Samples;

namespace NetworkTester.Engine.Runs;

/// <summary>What a runner reports through <c>IProgress&lt;RunSample&gt;</c>: at most one report per second per kind.</summary>
public abstract record RunSample
{
    private RunSample()
    {
    }

    public sealed record EchoSecond(SecondInterval Interval, LiveCounters Counters) : RunSample;

    public sealed record ThroughputSecond(ThroughputInterval Interval) : RunSample;

    public sealed record ConnectDone(ConnectAttempt Attempt) : RunSample;

    public sealed record MtuStep(MtuProbeResult Step) : RunSample;

    public sealed record HostSecond(HostMetricsSample Local, HostMetricsSample? Peer) : RunSample;

    /// <summary>Finalised probes (echoed, or lost past the late threshold), at most one batch per second; written to hourly chunks.</summary>
    public sealed record EchoBatch(EchoSample[] Samples) : RunSample;
}

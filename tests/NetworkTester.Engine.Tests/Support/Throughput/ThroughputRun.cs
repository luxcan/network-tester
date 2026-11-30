using NetworkTester.Domain.Samples;
using NetworkTester.Engine.Runners.TcpThroughput;
using NetworkTester.Engine.Runs;

namespace NetworkTester.Engine.Tests.Support.Throughput;

/// <summary>What one <see cref="ThroughputLoopback"/> direction produced; the end times are monotonic ns.</summary>
internal sealed record ThroughputRun(
    TcpThroughputRunnerOutput Output,
    ResponderReport Report,
    IReadOnlyList<ThroughputInterval> Seconds,
    RelayTestSession Session,
    long RunnerEndedNs,
    long ResponderEndedNs)
{
    /// <summary>Receiver goodput after the warm-up, Mbit/s (M-13).</summary>
    public double GoodputMbps => Output.SpanAfterOmitNs == 0 ? 0 : Output.BytesAfterOmit * 8.0 * 1_000 / Output.SpanAfterOmitNs;
}

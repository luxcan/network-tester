using NetworkTester.Domain.Latency;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Runs;

namespace NetworkTester.Engine.Runners.TcpConnect;

/// <summary>The connect runner's raw attempts (M-12); <see cref="ApplyTo"/> runs PRP 03's analyser and the attempts are stored as one chunk.</summary>
internal sealed record TcpConnectRunnerOutput(ConnectAttempt[] Attempts, TimeSpan InitialRto, TimeSpan Timeout, DateTimeOffset StartUtc, DateTimeOffset EndUtc)
    : TestRunnerOutput
{
    public override TestKind Kind => TestKind.TcpConnect;

    public override RunSummary ApplyTo(RunSummary summary, ResponderReport? peer)
    {
        ArgumentNullException.ThrowIfNull(summary);
        return summary with { Connect = ConnectTimeAnalyzer.Analyze(Attempts) };
    }

    public override IReadOnlyList<SampleChunk> FinalChunks(RunId run, DateTimeOffset runStartUtc) =>
        Attempts.Length == 0
            ? []
            : [new SampleChunk(run, SampleChunkKind.Connect, 0, StartUtc, EndUtc, Attempts.Length, SampleChunkCodec.EncodeConnect(Attempts))];
}

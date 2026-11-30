using NetworkTester.Domain.Badges;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Specs;
using NetworkTester.Domain.Throughput;
using NetworkTester.Engine.Runs;

namespace NetworkTester.Engine.Runners.TcpThroughput;

/// <summary>
/// One throughput direction's raw result (M-13): the RECEIVER's seconds (forward: the responder's Progress; reverse:
/// this side's own), the bytes and span after the warm-up on the receiver's clock, and the SENDER's statistics
/// (forward: this side's sockets; reverse: the responder's <c>Result.tcpStreams</c>). <see cref="ApplyTo"/> runs PRP 03's
/// <see cref="ThroughputAnalyzer"/>; the coordinator first binds the link speed ("% of link speed") and the responder's
/// report through <see cref="WithRunFacts"/>.
/// </summary>
internal sealed record TcpThroughputRunnerOutput(
    TcpThroughputSpec Spec,
    IReadOnlyList<ThroughputInterval> Intervals,
    long BytesAfterOmit,
    long SpanAfterOmitNs,
    IReadOnlyList<StreamTcpStats> LocalSenderStats,
    bool LocalStatsUnavailable,
    string AutoTuningLevel,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc) : TestRunnerOutput
{
    public override TestKind Kind => TestKind.TcpThroughput;

    /// <summary>The link speed set for this link (null = blank); filled by the coordinator.</summary>
    public int? LinkSpeedMbps { get; init; }

    /// <summary>The responder's <c>Result.tcpStreams</c> (reverse: the sender side); filled by the coordinator.</summary>
    public IReadOnlyList<StreamTcpStats>? PeerStreams { get; init; }

    public bool IsForward => Spec.Direction == TestDirection.InitiatorToResponder;

    /// <summary>The sender's statistics: this side's for forward, the responder's for reverse (empty when unavailable, G10).</summary>
    public IReadOnlyList<StreamTcpStats> SenderStats => IsForward ? (LocalStatsUnavailable ? [] : LocalSenderStats) : PeerStreams ?? [];

    /// <summary>The output with the coordinator's facts: the link speed and the responder's report.</summary>
    public TcpThroughputRunnerOutput WithRunFacts(int? linkSpeedMbps, ResponderReport? peer) =>
        this with { LinkSpeedMbps = linkSpeedMbps, PeerStreams = peer?.TcpStreams ?? PeerStreams };

    public ThroughputDirectionRaw ToRaw() => new(
        Spec.Direction,
        Spec.RateMbps,
        Spec.DurationPerDirection,
        Intervals,
        BytesAfterOmit,
        SpanAfterOmitNs,
        SenderStats,
        AutoTuningLevel);

    public override RunSummary ApplyTo(RunSummary summary, ResponderReport? peer)
    {
        ArgumentNullException.ThrowIfNull(summary);
        var bound = peer is null ? this : this with { PeerStreams = peer.TcpStreams };
        var direction = ThroughputAnalyzer.AnalyzeDirection(bound.ToRaw(), LinkSpeedMbps);
        var throughput = summary.Throughput ?? new ThroughputSummary(null, null);
        return summary with
        {
            Throughput = IsForward ? throughput with { Forward = direction } : throughput with { Reverse = direction },
        };
    }

    /// <summary>
    /// The sender statistics, one chunk per direction (index 0 forward, 1 reverse: the chunk key is run, kind and index);
    /// the per-second intervals are stored by the coordinator.
    /// </summary>
    public override IReadOnlyList<SampleChunk> FinalChunks(RunId run, DateTimeOffset runStartUtc)
    {
        var stats = SenderStats;
        return stats.Count == 0
            ? []
            : [new SampleChunk(run, SampleChunkKind.ThroughputStreams, IsForward ? 0 : 1, StartUtc, EndUtc, stats.Count, SampleChunkCodec.EncodeStreams(stats))];
    }

    /// <summary>"TCP stats unavailable" when a direction has no sender statistics (PRP 04 badge input).</summary>
    public override BadgeInputs ContributeTo(BadgeInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        return inputs with { SenderStatsMissing = inputs.SenderStatsMissing || SenderStats.Count == 0 };
    }
}

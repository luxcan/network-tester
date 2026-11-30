using NetworkTester.Domain.Mtu;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Runs;

namespace NetworkTester.Engine.Runners.PathMtu;

/// <summary>
/// One direction's raw tries (M-14). <see cref="ApplyTo"/> runs PRP 03's <see cref="MtuAnalyzer"/> and fills that
/// direction's half of <c>Summary.Mtu</c>. Reverse: the responder ran the search, so its <c>Result</c> (path MTU, ICMP
/// returned or blackholed) is authoritative; the sizes this side answered stand in only when no plausible Result came.
/// The tries are stored as one <see cref="SampleChunkKind.Mtu"/> chunk per direction (index 0 forward, 1 reverse); on
/// this initiator's copy the reverse chunk holds only the sizes that ARRIVED here (all acked), never a lost try; the
/// responder's copy holds that search's raw tries (<see cref="ResponderReport.MtuSteps"/>).
/// </summary>
internal sealed record PathMtuRunnerOutput(PathMtuSpec Spec, MtuProbeResult[] Steps, DateTimeOffset StartUtc, DateTimeOffset EndUtc)
    : TestRunnerOutput
{
    public override TestKind Kind => TestKind.PathMtu;

    public override RunSummary ApplyTo(RunSummary summary, ResponderReport? peer)
    {
        ArgumentNullException.ThrowIfNull(summary);
        var family = Spec.AddressFamily;
        var part = MtuAnalyzer.Analyze(Steps, family, osReportedPmtuBytes: null);
        if (Spec.Direction == TestDirection.ResponderToInitiator && peer?.Mtu is { } remote && IsPlausible(remote.ReversePathMtu))
        {
            part = part with
            {
                ReversePathMtu = remote.ReversePathMtu,
                ReverseLargestPayload = remote.ReversePathMtu is { } pathMtu ? MtuAnalyzer.LargestPayload(pathMtu, family) : null,
                IcmpReturnedReverse = remote.IcmpReturnedReverse,
            };
        }

        return summary with { Mtu = MtuSummaryMerge.Combine(summary.Mtu, part, Spec.Direction) };
    }

    /// <summary>
    /// The peer's path MTU is wire input (hostile until checked): only "not found" or one whose payload lies inside the
    /// granted search range can be the result of that search; anything else is ignored and this side's steps stand in.
    /// </summary>
    private bool IsPlausible(int? reversePathMtu) =>
        reversePathMtu is not { } pathMtu
        || (MtuAnalyzer.LargestPayload(pathMtu, Spec.AddressFamily) is var payload && payload >= Spec.FloorBytes && payload <= Spec.CeilingBytes);

    public override IReadOnlyList<SampleChunk> FinalChunks(RunId run, DateTimeOffset runStartUtc) =>
        Steps.Length == 0 ? [] : [Chunk(run, Spec.Direction, Steps, StartUtc, EndUtc)];

    /// <summary>One direction's tries as its <see cref="SampleChunkKind.Mtu"/> chunk (index 0 forward, 1 reverse), on either device's copy.</summary>
    public static SampleChunk Chunk(RunId run, TestDirection direction, ReadOnlySpan<MtuProbeResult> steps, DateTimeOffset startUtc, DateTimeOffset endUtc) =>
        new(run, SampleChunkKind.Mtu, direction == TestDirection.InitiatorToResponder ? 0 : 1, startUtc, endUtc, steps.Length, SampleChunkCodec.EncodeMtu(steps));
}

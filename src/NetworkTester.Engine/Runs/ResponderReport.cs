using NetworkTester.Domain.Badges;
using NetworkTester.Domain.HostMetrics;
using NetworkTester.Domain.Mtu;
using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Specs;

namespace NetworkTester.Engine.Runs;

/// <summary>
/// The responder's side of one test (<c>Result</c>, P-4.1), all chunks merged: which probes arrived (bit i = seq
/// <see cref="FirstSeq"/> + i) and when (its monotonic ns, in bitmap order), sender TCP stats, MTU, its badges.
/// </summary>
public sealed record ResponderReport(
    TestKind Test,
    long Received,
    byte[] ReceivedBitmap,
    long[] ReceiveTimesNs,
    uint FirstSeq,
    int? TtlSeen,
    int? TosSeen,
    IReadOnlyList<StreamTcpStats> TcpStreams,
    MtuSummary? Mtu,
    IReadOnlyList<TrustBadge> Badges,
    HostMetricsSample? HostSummary)
{
    /// <summary>
    /// PRP 11: the raw tries of the reverse Find MTU search this responder ran, kept on this device's own copy of the run
    /// as its <see cref="Domain.Runs.SampleChunkKind.Mtu"/> chunk. In process only: <c>Result</c> (P-4.1) carries the
    /// analysed <c>mtu</c>, never the tries, so a merged peer report has none.
    /// </summary>
    public IReadOnlyList<MtuProbeResult> MtuSteps { get; init; } = [];

    /// <summary>A report with nothing in it (a test that measures on the initiator only).</summary>
    public static ResponderReport Empty(TestKind test) => new(test, 0, [], [], 0, null, null, [], null, [], null);
}

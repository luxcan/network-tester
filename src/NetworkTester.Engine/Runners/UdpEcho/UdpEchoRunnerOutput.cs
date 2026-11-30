using NetworkTester.Domain.Badges;
using NetworkTester.Domain.Latency;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Runs;
using NetworkTester.Engine.Timing;
using NetworkTester.Protocol.Messages;

namespace NetworkTester.Engine.Runners.UdpEcho;

/// <summary>
/// The echo runner's raw result: one sample per sent probe (send order, warm-up included, each with the size actually
/// sent) and the schedule drift. The other coverage facts (review M4) are the stored run's: DSCP and duration in
/// <c>Run.Granted</c>, the peer's data port from <c>TestAccept</c>; the bad echoes are logged. <see cref="ApplyTo"/> is
/// the only consumer of the responder's <c>Result</c>: it re-bases the responder's bitmap onto this side's first seq,
/// fills the responder receive time of probes whose echo was lost, and calls PRP 03's <see cref="LatencyAnalyzer"/>.
/// "No echo at all" and "return path blocked" are the analyser's <see cref="LatencySummary.NoEchoes"/> and
/// <see cref="LatencySummary.ReturnPathBlocked"/>, which PRP 04 words — never "100 % loss".
/// </summary>
internal sealed record UdpEchoRunnerOutput(
    UdpEchoSpec Spec,
    EchoSample[] Samples,
    uint FirstSeq,
    IReadOnlyList<uint> Duplicates,
    DateTimeOffset StartUtc,
    long IntervalNs,
    ScheduleDriftStats Drift,
    long BadMacs) : TestRunnerOutput
{
    public override TestKind Kind => TestKind.UdpEcho;

    /// <summary>This device's clock steps (initiator monotonic ns, PRP 12): each splits the M-8 fit.</summary>
    public IReadOnlyList<long> TimeStepsNs { get; init; } = [];

    /// <summary>
    /// The latency raw data with the responder's view merged in; a missing report leaves the bitmap empty
    /// ("unavailable", so no loss direction is claimed).
    /// </summary>
    public LatencyRaw ToRaw(ResponderReport? peer)
    {
        var samples = (EchoSample[])Samples.Clone();
        var bitmap = peer is null ? [] : Rebase(peer, samples);
        return new LatencyRaw(samples, FirstSeq, bitmap, Duplicates, StartUtc, IntervalNs, Spec.LateThreshold.Ticks * TimeSpan.NanosecondsPerTick, TimeStepsNs, null);
    }

    /// <summary>
    /// Latency under load (<see cref="UdpEchoSpec.MeasureUnderLoad"/>) is PRP 10's; otherwise the first echo phase of a
    /// run fills <see cref="RunSummary.Latency"/> and a later one (latency after load) leaves it.
    /// </summary>
    public override RunSummary ApplyTo(RunSummary summary, ResponderReport? peer)
    {
        ArgumentNullException.ThrowIfNull(summary);
        if (Spec.MeasureUnderLoad || summary.Latency is not null)
        {
            return summary;
        }

        return summary with { Latency = new LatencyAnalyzer().Analyze(ToRaw(peer)) };
    }

    public override BadgeInputs ContributeTo(BadgeInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        return inputs with
        {
            PacketsScheduled = inputs.PacketsScheduled + Drift.Sent,
            PacketsSentLate = inputs.PacketsSentLate + Drift.LateCount,
            InitiatorSent = (inputs.InitiatorSent ?? 0) + Samples.Length,
        };
    }

    /// <summary>The responder's bitmap (bit j = its first seq + j) as bit i = this side's first seq + i.</summary>
    private byte[] Rebase(ResponderReport peer, EchoSample[] samples)
    {
        var bitmap = new byte[ResultEncoding.BitmapLength(samples.Length)];
        var timeIndex = 0;
        var bits = peer.ReceivedBitmap.Length * 8;
        for (var j = 0; j < bits; j++)
        {
            if (!ResultEncoding.IsReceived(peer.ReceivedBitmap, j))
            {
                continue;
            }

            var index = unchecked(peer.FirstSeq + (uint)j - FirstSeq);
            var time = timeIndex < peer.ReceiveTimesNs.Length ? peer.ReceiveTimesNs[timeIndex] : (long?)null;
            timeIndex++;
            if (index >= (uint)samples.Length)
            {
                continue;
            }

            ResultEncoding.SetReceived(bitmap, (int)index);
            var sample = samples[index];
            if (sample.ResponderReceiveNs is null && time is >= 0 and < long.MaxValue)
            {
                samples[index] = new EchoSample(
                    sample.Seq, sample.SizeClass, sample.PayloadBytes, sample.SendNs, sample.ReceiveNs, sample.TurnaroundNs, time,
                    sample.Status, sample.IsWarmup, sample.LoadDirection);
            }
        }

        return bitmap;
    }
}

using NetworkTester.Domain.Badges;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Runners.UdpEcho;
using NetworkTester.Engine.Runs;
using NetworkTester.Engine.Timing;
using NetworkTester.Protocol.Messages;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Runners;

public sealed class UdpEchoRunnerOutputTests
{
    private const long Ms = 1_000_000;
    private const uint FirstSeq = uint.MaxValue - 1;   // the run wraps

    [Fact]
    public void ApplyTo_PeerReport_BuildsLatencyRawFromLocalSamplesAndPeerBitmap()
    {
        // Probes 0..3: 0 and 1 echoed, 2 reached the responder but its echo was lost, 3 never arrived.
        var output = Output(
            Received(0, 10 * Ms, 2 * Ms, 500),
            Received(1, 11 * Ms, 2 * Ms, 600),
            Lost(2),
            Lost(3));
        var bitmap = new byte[1];
        ResultEncoding.SetReceived(bitmap, 0);
        ResultEncoding.SetReceived(bitmap, 1);
        ResultEncoding.SetReceived(bitmap, 2);
        var report = new ResponderReport(TestKind.UdpEcho, 3, bitmap, [500, 600, 700], FirstSeq, null, null, [], null, [], null);

        var raw = output.ToRaw(report);
        var summary = output.ApplyTo(RunSummary.Empty, report);

        raw.FirstSeq.Should().Be(FirstSeq);
        raw.Samples.Span[2].ResponderReceiveNs.Should().Be(700, "the responder's receive time fills a probe whose echo was lost");
        summary.Latency.Should().NotBeNull();
        summary.Latency!.SmallLoss.LostReverse.Should().Be(1);
        summary.Latency.SmallLoss.LostForward.Should().Be(1);
    }

    [Fact]
    public void ApplyTo_ResponderBitmapStartsLater_RebasedOntoInitiatorFirstSeq()
    {
        var output = Output(Lost(0), Received(1, 10 * Ms, Ms, 5), Received(2, 10 * Ms, Ms, 6));
        var bitmap = new byte[1];
        ResultEncoding.SetReceived(bitmap, 0);
        ResultEncoding.SetReceived(bitmap, 1);
        var report = new ResponderReport(TestKind.UdpEcho, 2, bitmap, [5, 6], unchecked(FirstSeq + 1), null, null, [], null, [], null);

        var raw = output.ToRaw(report);

        ResultEncoding.IsReceived(raw.ReceivedBitmap.Span, 0).Should().BeFalse("the responder's first seq was the second probe");
        ResultEncoding.IsReceived(raw.ReceivedBitmap.Span, 1).Should().BeTrue();
        ResultEncoding.IsReceived(raw.ReceivedBitmap.Span, 2).Should().BeTrue();
    }

    [Fact]
    public void ApplyTo_NoReport_BitmapUnavailableAndNoDirectionClaimed()
    {
        var output = Output(Received(0, 10 * Ms, Ms, 1), Lost(1));

        var summary = output.ApplyTo(RunSummary.Empty, null);

        summary.Latency!.SmallLoss.LostForward.Should().BeNull();
        summary.Latency.SmallLoss.LostReverse.Should().BeNull();
    }

    [Fact]
    public void ApplyTo_UnderLoadOrSecondEchoPhase_LeavesLatencyAlone()
    {
        var first = Output(Received(0, 10 * Ms, Ms, 1)).ApplyTo(RunSummary.Empty, null);
        var underLoad = Output(Received(0, 99 * Ms, Ms, 1)) with { Spec = UdpEchoSpec.UnderLoad(TimeSpan.FromSeconds(5)) };

        underLoad.ApplyTo(RunSummary.Empty, null).Latency.Should().BeNull("latency under load is PRP 10's");
        Output(Received(0, 99 * Ms, Ms, 1)).ApplyTo(first, null).Latency.Should().BeSameAs(first.Latency, "the first echo phase fills Latency");
    }

    [Fact]
    public void ContributeTo_Drift_AddsScheduledAndLate()
    {
        var output = Output(Received(0, 10 * Ms, Ms, 1)) with { Drift = new ScheduleDriftStats(100, 4, Ms, 3 * Ms, 5 * Ms) };
        var inputs = new BadgeInputs
        {
            LocalName = "HQ",
            PeerName = "Branch-02",
            LocalIsInitiator = true,
            Profile = ProfileKind.QuickCheck,
            Summary = RunSummary.Empty,
            MeasuringSpans = [],
        };

        var contributed = output.ContributeTo(inputs);

        contributed.PacketsScheduled.Should().Be(100);
        contributed.PacketsSentLate.Should().Be(4);
        contributed.InitiatorSent.Should().Be(1);
    }

    private static UdpEchoRunnerOutput Output(params EchoSample[] samples) => new(
        UdpEchoSpec.Default(TimeSpan.FromSeconds(1)) with { WarmupProbes = 0 },
        samples,
        FirstSeq,
        [],
        TestTimes.Start,
        20 * Ms,
        new ScheduleDriftStats(samples.Length, 0, 2 * Ms, 0, 0),
        0);

    private static EchoSample Received(int index, long rttNs, long turnaroundNs, long responderNs) =>
        new(unchecked(FirstSeq + (uint)index), SizeClass.Small, 72, index * 20 * Ms, (index * 20 * Ms) + rttNs, turnaroundNs, responderNs,
            EchoStatus.Received, isWarmup: false, null);

    private static EchoSample Lost(int index) =>
        new(unchecked(FirstSeq + (uint)index), SizeClass.Small, 72, index * 20 * Ms, null, null, null, EchoStatus.Lost, isWarmup: false, null);
}

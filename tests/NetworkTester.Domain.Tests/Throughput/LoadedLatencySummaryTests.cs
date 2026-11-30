using NetworkTester.Domain.Latency;
using NetworkTester.Domain.Specs;
using NetworkTester.Domain.Statistics;
using NetworkTester.Domain.Tests.Support;
using NetworkTester.Domain.Throughput;
using NetworkTester.Domain.Verdicts;

namespace NetworkTester.Domain.Tests.Throughput;

public class LoadedLatencySummaryTests
{
    private const long LoadedIntervalNs = 50_000_000;
    private static readonly LatencyAnalyzer s_analyzer = new();

    [Theory]
    [InlineData(-3, BufferbloatGrade.Good)]
    [InlineData(29.9, BufferbloatGrade.Good)]
    [InlineData(30, BufferbloatGrade.Fair)]
    [InlineData(200, BufferbloatGrade.Fair)]
    [InlineData(200.1, BufferbloatGrade.Poor)]
    public void Grade_Boundaries(double increaseMs, BufferbloatGrade expected)
    {
        LoadedLatencySummary.Grade(increaseMs).Should().Be(expected);
    }

    [Fact]
    public void Compute_IncreasePerDirection_OnlyTaggedProbes()
    {
        var idle = s_analyzer.Analyze(EchoSamples.Steady(1_500, 12.4).Build());
        // 20 pps for 10 s loading HQ → Branch-02: the 2 omit seconds read 300 ms and are untagged (PRP 10 G12), the rest 18.6 ms.
        var forward = EchoSamples.Steady(200, 18.6, LoadedIntervalNs)
            .Rtt(i => i < 40 ? 300 : 18.6)
            .Lose(150)
            .Loaded(TestDirection.InitiatorToResponder, 40, 200)
            .WithBitmap()
            .Build();
        var reverse = EchoSamples.Steady(220, 250, LoadedIntervalNs)
            .Loaded(TestDirection.ResponderToInitiator, 50, 210)
            .Build();
        var afterLoad = s_analyzer.Analyze(EchoSamples.Steady(100, 12.6).Build());

        var summary = LoadedLatencySummary.Compute(idle, forward, reverse, afterLoad);

        summary.IdleP50Ms.Should().BeApproximately(12.4, 1e-9);
        summary.IdleP95Ms.Value!.Value.Should().BeApproximately(12.4, 1e-9);
        summary.ForwardLoadedP50Ms.Should().BeApproximately(18.6, 1e-9);
        summary.ForwardLoadedP95Ms.Value!.Value.Should().BeApproximately(18.6, 1e-9);
        summary.ForwardIncreaseMs.Should().BeApproximately(6.2, 1e-9);
        summary.ForwardGrade.Should().Be(BufferbloatGrade.Good);
        summary.ForwardLoss!.Sent.Should().Be(160);
        summary.ForwardLoss.Lost.Should().Be(1);
        summary.ForwardLoss.LostForward.Should().Be(1);
        summary.ReverseIncreaseMs.Should().BeApproximately(237.6, 1e-9);
        summary.ReverseGrade.Should().Be(BufferbloatGrade.Poor);
        summary.ReverseLoss!.Sent.Should().Be(160);
        summary.AfterLoadP50Ms.Should().BeApproximately(12.6, 1e-9);
        summary.Dscp.Should().Be(0);
    }

    [Fact]
    public void Compute_NoLoadedRaw_DirectionNull()
    {
        var idle = s_analyzer.Analyze(EchoSamples.Steady(100, 12).Build());

        var summary = LoadedLatencySummary.Compute(idle, null, EchoSamples.Steady(100, 30).Build(), null);

        summary.ForwardLoadedP50Ms.Should().BeNull();
        summary.ForwardGrade.Should().BeNull();
        summary.ForwardLoadedP95Ms.Should().Be(PercentileValue.None);
        summary.ReverseLoss.Should().BeNull();
        summary.AfterLoadP50Ms.Should().BeNull();
    }
}

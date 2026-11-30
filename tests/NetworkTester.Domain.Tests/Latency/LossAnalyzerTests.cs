using NetworkTester.Domain.Latency;
using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Specs;
using NetworkTester.Domain.Tests.Support;

namespace NetworkTester.Domain.Tests.Latency;

public class LossAnalyzerTests
{
    [Fact]
    public void AllLost_LossIs100Percent_OneEpisode()
    {
        var raw = EchoSamples.Steady(100, 10).Lose([.. Enumerable.Range(0, 100)]).Build();

        var loss = LossAnalyzer.Analyze(raw, SizeClass.Small);

        loss.LossPercent.Should().Be(100);
        loss.Lost.Should().Be(100);
        loss.Episodes.Should().Be(1);
        loss.LongestBurstProbes.Should().Be(100);
        loss.LongestGapMs.Should().BeApproximately(2_000, 1e-6);
    }

    [Fact]
    public void ZeroSamples_DenominatorZero_LossNull()
    {
        var loss = LossAnalyzer.Analyze(EchoSamples.Steady(0, 10).Build(), SizeClass.Small);

        loss.Sent.Should().Be(0);
        loss.Denominator.Should().Be(0);
        loss.LossPercent.Should().BeNull();
        loss.ReorderedPercent.Should().BeNull();
        loss.Episodes.Should().Be(0);
    }

    [Fact]
    public void OneLostOf2900At20ms_GapIs20ms()
    {
        var loss = LossAnalyzer.Analyze(EchoSamples.Steady(2_900, 12).Lose(1_400).Build(), SizeClass.Small);

        loss.Lost.Should().Be(1);
        loss.Sent.Should().Be(2_900);
        loss.Episodes.Should().Be(1);
        loss.LongestBurstProbes.Should().Be(1);
        loss.LongestGapMs.Should().BeApproximately(20, 1e-9);
        loss.Bursts.Should().BeEmpty();
    }

    [Fact]
    public void WarmupLoss_ExcludedFromLossAndEpisodes()
    {
        var loss = LossAnalyzer.Analyze(EchoSamples.Steady(100, 10).Warmup(5).Lose(2).Build(), SizeClass.Small);

        loss.Sent.Should().Be(95);
        loss.Lost.Should().Be(0);
        loss.Episodes.Should().Be(0);
        loss.LossPercent.Should().Be(0);
    }

    [Fact]
    public void Late_CountsAsLossNotReceived()
    {
        var loss = LossAnalyzer.Analyze(EchoSamples.Steady(100, 10).Late(50).Build(), SizeClass.Small);

        loss.Late.Should().Be(1);
        loss.Received.Should().Be(99);
        loss.Lost.Should().Be(0);
        loss.LossPercent.Should().Be(1);
        loss.Episodes.Should().Be(1);
    }

    [Fact]
    public void InFlightAtStop_ExcludedFromDenominator()
    {
        var loss = LossAnalyzer.Analyze(EchoSamples.Steady(100, 10).Lose(40).InFlight(97, 98, 99).Build(), SizeClass.Small);

        loss.Sent.Should().Be(100);
        loss.InFlightAtStop.Should().Be(3);
        loss.Denominator.Should().Be(97);
        loss.LossPercent.Should().BeApproximately(100.0 / 97, 1e-12);
    }

    [Fact]
    public void DuplicateFirstPacket_CountedOnce_NotInRtt()
    {
        var raw = EchoSamples.Steady(100, 10).Duplicate(0).Build();

        var loss = LossAnalyzer.Analyze(raw, SizeClass.Small);
        var summary = new LatencyAnalyzer().Analyze(raw);

        loss.Duplicates.Should().Be(1);
        loss.Received.Should().Be(100);
        summary.Small.Count.Should().Be(100);
    }

    [Fact]
    public void Reorder_CountAndMaxExtent()
    {
        // Seq offsets 0..5 arrive in the order 0, 1, 4, 2, 3, 5.
        var builder = EchoSamples.Steady(6, 10);
        long At(int slot) => EchoSamples.BaseSendNs + 100_000_000 + (slot * 1_000_000L);
        builder.ArriveAt(0, At(0)).ArriveAt(1, At(1)).ArriveAt(4, At(2)).ArriveAt(2, At(3)).ArriveAt(3, At(4)).ArriveAt(5, At(5));

        var loss = LossAnalyzer.Analyze(builder.Build(), SizeClass.Small);

        loss.Reordered.Should().Be(2);
        loss.MaxReorderExtent.Should().Be(2);
        loss.ReorderedPercent.Should().BeApproximately(200.0 / 6, 1e-12);
    }

    [Fact]
    public void SeqWrap_NoFalseReorder()
    {
        var raw = EchoSamples.Steady(64, 10, firstSeq: 0xFFFFFFF0).Duplicate(20).Build();

        var loss = LossAnalyzer.Analyze(raw, SizeClass.Small);

        loss.Reordered.Should().Be(0);
        loss.Duplicates.Should().Be(1);
    }

    [Fact]
    public void Bitmap_SplitsForwardAndReverse()
    {
        var raw = EchoSamples.Steady(100, 10).Lose(10, 11).LoseReverse(50).WithBitmap().Build();

        var loss = LossAnalyzer.Analyze(raw, SizeClass.Small);

        loss.LostForward.Should().Be(2);
        loss.LostReverse.Should().Be(1);
    }

    [Fact]
    public void NoBitmap_DirectionUnknown()
    {
        var loss = LossAnalyzer.Analyze(EchoSamples.Steady(100, 10).Lose(10).Build(), SizeClass.Small);

        loss.LostForward.Should().BeNull();
        loss.LostReverse.Should().BeNull();
    }

    [Fact]
    public void Episode_AllForward_HasForwardDirection()
    {
        var raw = EchoSamples.Steady(500, 10).Lose([.. Enumerable.Range(100, 60)]).WithBitmap().Build();

        var burst = LossAnalyzer.Analyze(raw, SizeClass.Small).Bursts.Should().ContainSingle().Subject;

        burst.Direction.Should().Be(TestDirection.InitiatorToResponder);
        burst.Probes.Should().Be(60);
    }

    [Fact]
    public void MixedEpisode_DirectionNull()
    {
        var raw = EchoSamples.Steady(500, 10)
            .Lose([.. Enumerable.Range(100, 30)])
            .LoseReverse([.. Enumerable.Range(130, 30)])
            .WithBitmap()
            .Build();

        var burst = LossAnalyzer.Analyze(raw, SizeClass.Small).Bursts.Should().ContainSingle().Subject;

        burst.Direction.Should().BeNull();
    }

    [Fact]
    public void ThreeSecondOutage_IsBurstWithWallClockTimes()
    {
        var raw = EchoSamples.Steady(1_000, 10).Lose([.. Enumerable.Range(200, 150)]).Build();

        var loss = LossAnalyzer.Analyze(raw, SizeClass.Small);

        var burst = loss.Bursts.Should().ContainSingle().Subject;
        burst.StartUtc.Should().Be(EchoSamples.StartUtc.AddSeconds(4));
        burst.EndUtc.Should().Be(EchoSamples.StartUtc.AddSeconds(7));
        burst.GapMs.Should().BeApproximately(3_000, 1e-9);
        loss.LongestGapMs.Should().BeApproximately(3_000, 1e-9);
    }

    [Fact]
    public void LargeClass_CountedSeparately()
    {
        var raw = EchoSamples.Steady(300, 10).Large(every: 10).Lose(9, 19, 29, 5).Build();

        var small = LossAnalyzer.Analyze(raw, SizeClass.Small);
        var large = LossAnalyzer.Analyze(raw, SizeClass.Large);

        small.Sent.Should().Be(270);
        small.Lost.Should().Be(1);
        large.Sent.Should().Be(30);
        large.Lost.Should().Be(3);
        large.Episodes.Should().Be(1);
        large.LongestGapMs.Should().BeApproximately(600, 1e-9);
    }

    [Fact]
    public void LossAtEnd_GapAddsNominalSpacing()
    {
        var loss = LossAnalyzer.Analyze(EchoSamples.Steady(100, 10).Lose(98, 99).Build(), SizeClass.Small);

        loss.LongestGapMs.Should().BeApproximately(40, 1e-9);
    }
}

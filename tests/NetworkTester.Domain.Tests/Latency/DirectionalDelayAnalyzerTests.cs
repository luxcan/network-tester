using NetworkTester.Domain.Latency;
using NetworkTester.Domain.Tests.Support;

namespace NetworkTester.Domain.Tests.Latency;

public class DirectionalDelayAnalyzerTests
{
    private const int PerMinute = 3_000;
    private const long Offset = 100_000_000_000_000;

    [Fact]
    public void ConstantOffsetAndDrift_VariationNearZero()
    {
        var raw = EchoSamples.Steady(5 * PerMinute, 12).WithResponderTimes(Offset, driftPpm: 50).Build();

        var summary = DirectionalDelayAnalyzer.Analyze(raw)!;

        summary.ForwardVariationP95Ms.Value!.Value.Should().BeLessThan(0.01);
        summary.ReverseVariationP95Ms.Value!.Value.Should().BeLessThan(0.01);
        summary.ForwardJitterMs!.Value.Should().BeLessThan(0.01);
        summary.ForwardLargestRiseMs.Should().BeNull();
        summary.ReverseLargestRiseMs.Should().BeNull();
        summary.Segments.Should().Be(1);
    }

    [Fact]
    public void ReverseRise40msAtMinute3_ForwardSteady()
    {
        var raw = EchoSamples.Steady(7 * PerMinute, 12)
            .ReverseDelay(i => i / PerMinute == 3 ? 40 : 0)
            .WithResponderTimes(Offset, driftPpm: 20)
            .Build();

        var summary = DirectionalDelayAnalyzer.Analyze(raw)!;

        summary.ReverseLargestRiseMs!.Value.Should().BeApproximately(40, 1);
        summary.ReverseLargestRiseAtUtc.Should().Be(EchoSamples.StartUtc.AddMinutes(3));
        summary.ForwardLargestRiseMs.Should().BeNull();
        summary.ForwardLargestRiseAtUtc.Should().BeNull();
    }

    [Fact]
    public void TimeStep_SplitsFit_NoFalseRise()
    {
        var builder = EchoSamples.Steady(5 * PerMinute, 12).ResponderClockStep(2 * PerMinute, 500).WithResponderTimes(Offset, driftPpm: 0);
        var raw = builder.TimeStepAt(EchoSamples.SendNsOf(2 * PerMinute)).Build();
        var unsplit = builder.Build() with { TimeStepsNs = [] };

        var summary = DirectionalDelayAnalyzer.Analyze(raw)!;

        summary.Segments.Should().Be(2);
        summary.ForwardLargestRiseMs.Should().BeNull();
        summary.ReverseLargestRiseMs.Should().BeNull();
        DirectionalDelayAnalyzer.Analyze(unsplit)!.ForwardLargestRiseMs.Should().BeGreaterThan(20);
    }

    [Fact]
    public void TimeStep_PerDirectionJitterSkipsThePairAcrossTheStep()
    {
        var builder = EchoSamples.Steady(5 * PerMinute, 12).ResponderClockStep(2 * PerMinute, 500).WithResponderTimes(Offset, driftPpm: 0);
        var raw = builder.TimeStepAt(EchoSamples.SendNsOf(2 * PerMinute)).Build();
        var unsplit = builder.Build() with { TimeStepsNs = [] };

        DirectionalDelayAnalyzer.Analyze(raw)!.ForwardJitterMs!.Value.Should().BeLessThan(0.001);
        DirectionalDelayAnalyzer.Analyze(unsplit)!.ForwardJitterMs!.Value.Should().BeGreaterThan(0.01);
    }

    [Fact]
    public void NoResponderTimes_ReturnsNull()
    {
        DirectionalDelayAnalyzer.Analyze(EchoSamples.Steady(500, 12).Build()).Should().BeNull();
    }

    [Fact]
    public void ShortRun_UsesTenSecondBins()
    {
        var raw = EchoSamples.Steady(PerMinute, 12)
            .ReverseDelay(i => i >= 1_500 && i < 2_000 ? 30 : 0)
            .WithResponderTimes(Offset, driftPpm: 0)
            .Build();

        var summary = DirectionalDelayAnalyzer.Analyze(raw)!;

        summary.ReverseLargestRiseMs!.Value.Should().BeApproximately(30, 6);
        summary.ReverseLargestRiseAtUtc.Should().Be(EchoSamples.StartUtc.AddSeconds(30));
    }
}

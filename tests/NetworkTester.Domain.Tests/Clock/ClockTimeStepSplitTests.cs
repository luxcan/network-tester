using NetworkTester.Domain.Latency;
using NetworkTester.Domain.Tests.Support;

namespace NetworkTester.Domain.Tests.Clock;

/// <summary>PRP 12 task 5: PRP 03's analyser already fits each segment between <see cref="LatencyRaw.TimeStepsNs"/> on its own (M-8).</summary>
public class ClockTimeStepSplitTests
{
    private const int PerMinute = 3_000;

    [Fact]
    public void DirectionalDelayAnalyzer_TimeStepMidRun_FitsEachSegment()
    {
        // The responder's clock offset jumps 300 ms two minutes in, exactly where this device saw its clock step.
        var builder = EchoSamples.Steady(5 * PerMinute, 12).ResponderClockStep(2 * PerMinute, 300).WithResponderTimes(100_000_000_000_000, driftPpm: 20);
        var raw = builder.TimeStepAt(EchoSamples.SendNsOf(2 * PerMinute)).Build();

        var summary = DirectionalDelayAnalyzer.Analyze(raw)!;

        summary.Segments.Should().Be(2);
        summary.ForwardVariationP95Ms.Value!.Value.Should().BeLessThan(0.5, "each segment has its own lower envelope: no false rise");
        summary.ReverseVariationP95Ms.Value!.Value.Should().BeLessThan(0.5);
        summary.ForwardLargestRiseMs.Should().BeNull();
    }
}

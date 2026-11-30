using NetworkTester.Domain.Clock;

namespace NetworkTester.Domain.Tests.Clock;

public class TimeStepDetectorTests
{
    private const long SecondNs = 1_000_000_000;
    private static readonly DateTimeOffset s_start = new(2026, 3, 2, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void TimeStepDetector_FiftyPpmDriftFor72Hours_NoStep()
    {
        var detector = new TimeStepDetector();
        var steps = 0;
        for (long second = 0; second < 259_200; second++)
        {
            // The wall clock runs 50 ppm fast against the monotonic clock: about 13 s over 72 h.
            var wall = s_start.AddTicks((long)(second * TimeSpan.TicksPerSecond * (1 + 50e-6)));
            if (detector.Observe(wall, second * SecondNs) is not null)
            {
                steps++;
            }
        }

        steps.Should().Be(0);
    }

    [Fact]
    public void TimeStepDetector_ForwardJump250ms_ReportsOneStep() => AssertOneStep(250);

    [Fact]
    public void TimeStepDetector_BackwardJump250ms_ReportsOneStep() => AssertOneStep(-250);

    [Fact]
    public void TimeStepDetector_Jump150ms_NoStep()
    {
        var detector = new TimeStepDetector();
        for (long second = 0; second < 300; second++)
        {
            detector.Observe(s_start.AddSeconds(second).AddMilliseconds(second >= 100 ? 150 : 0), second * SecondNs).Should().BeNull();
        }
    }

    [Fact]
    public void TimeStepDetector_SlewOf300msOverFiveMinutes_NoStep()
    {
        var detector = new TimeStepDetector();
        for (long second = 0; second < 600; second++)
        {
            // w32time slewing: +300 ms spread evenly over minutes 2 to 7 (1 ms a second).
            var slewMs = Math.Clamp(second - 120, 0, 300);
            detector.Observe(s_start.AddSeconds(second).AddMilliseconds(slewMs), second * SecondNs).Should().BeNull();
        }
    }

    private static void AssertOneStep(int stepMs)
    {
        var detector = new TimeStepDetector();
        var reported = new List<TimeStep>();
        for (long second = 0; second < 300; second++)
        {
            var wall = s_start.AddSeconds(second).AddMilliseconds(second >= 100 ? stepMs : 0);
            if (detector.Observe(wall, second * SecondNs) is { } step)
            {
                reported.Add(step);
            }
        }

        reported.Should().ContainSingle();
        reported[0].StepMs.Should().BeApproximately(stepMs, 0.001);
        reported[0].MonotonicNs.Should().Be(100 * SecondNs);
        reported[0].AtUtc.Should().Be(s_start.AddSeconds(100).AddMilliseconds(stepMs));
    }
}

using NetworkTester.Domain.Latency;

namespace NetworkTester.Domain.Tests.Latency;

public class LevelShiftDetectorTests
{
    private static readonly DateTimeOffset s_start = new(2026, 3, 2, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void StepFrom12To19AtMinute31_Reported()
    {
        var minutes = Enumerable.Range(0, 60).Select(m => (double?)(m < 31 ? 12 : 19)).ToArray();

        var shift = LevelShiftDetector.Detect(minutes, s_start);

        shift.Should().Be(new LevelShift(12, 19, s_start.AddMinutes(31)));
    }

    [Fact]
    public void TwentyPercentNotHeldFiveMinutes_NoStep()
    {
        var minutes = Enumerable.Range(0, 60).Select(m => (double?)(m is >= 20 and < 24 ? 19 : 12)).ToArray();

        LevelShiftDetector.Detect(minutes, s_start).Should().BeNull();
    }

    [Fact]
    public void ExactlyTwentyPercent_NoStep()
    {
        var minutes = Enumerable.Range(0, 30).Select(m => (double?)(m < 10 ? 10 : 12)).ToArray();

        LevelShiftDetector.Detect(minutes, s_start).Should().BeNull();
    }

    [Fact]
    public void StepDown_Reported()
    {
        var minutes = Enumerable.Range(0, 20).Select(m => (double?)(m < 8 ? 20 : 10)).ToArray();

        LevelShiftDetector.Detect(minutes, s_start).Should().Be(new LevelShift(20, 10, s_start.AddMinutes(8)));
    }

    [Fact]
    public void MissingMinute_BreaksWindow()
    {
        var minutes = Enumerable.Range(0, 14).Select(m => (double?)(m < 8 ? 12 : 19)).ToArray();
        minutes[10] = null;

        LevelShiftDetector.Detect(minutes, s_start).Should().BeNull();
    }

    [Fact]
    public void FewerThanTenMinutes_NotEvaluated()
    {
        var minutes = Enumerable.Range(0, 9).Select(m => (double?)(m < 5 ? 12 : 19)).ToArray();

        LevelShiftDetector.Detect(minutes, s_start).Should().BeNull();
    }
}

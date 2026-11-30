using NetworkTester.Domain.Verdicts;

namespace NetworkTester.Domain.Tests.Verdicts;

public class CallsThresholdsTests
{
    [Fact]
    public void Provisional_MatchesFeatures()
    {
        var set = CallsThresholds.Provisional;

        set.Should().Be(new CallsThresholds(1, "Calls", true, 1.0, 200, 300, 50, 30));
    }
}

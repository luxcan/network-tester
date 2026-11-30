using NetworkTester.Tests.Shared;

namespace NetworkTester.Storage.Tests.Support;

public sealed class TestTimesTests
{
    [Fact]
    public void NewFakeTime_StartsAtFixedUtcInstant()
    {
        var time = TestTimes.NewFakeTime();

        time.GetUtcNow().Should().Be(new DateTimeOffset(2026, 1, 15, 9, 12, 0, TimeSpan.Zero));
        TestTimes.Start.Offset.Should().Be(TimeSpan.Zero);
    }
}

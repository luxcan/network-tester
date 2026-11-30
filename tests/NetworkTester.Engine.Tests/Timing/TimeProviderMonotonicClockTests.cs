using NetworkTester.Engine.Timing;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Timing;

public sealed class TimeProviderMonotonicClockTests
{
    [Fact]
    public void NowNs_FakeTimeAdvancedOneSecond_ReturnsOneBillionMore()
    {
        var time = TestTimes.NewFakeTime();
        var clock = new TimeProviderMonotonicClock(time);
        var before = clock.NowNs();

        time.Advance(TimeSpan.FromSeconds(1));

        (clock.NowNs() - before).Should().Be(1_000_000_000);
    }

    [Fact]
    public void NowNs_ThirtyDayTimestamp_DoesNotOverflow()
    {
        var time = TestTimes.NewFakeTime();
        var clock = new TimeProviderMonotonicClock(time);

        time.Advance(TimeSpan.FromDays(30) + TimeSpan.FromTicks(1));

        clock.NowNs().Should().Be((30L * 86_400 * 1_000_000_000) + 100, "G1: exact to the provider's 100 ns tick after 30 days");
    }

    [Theory]
    [InlineData(3_579_545L)]   // an ACPI PM timer frequency: the remainder path matters
    [InlineData(10_000_000L)]
    [InlineData(1_000_000_000L)]
    public void ToNanoseconds_ThirtyDaysOfTicksAtAnyFrequency_IsExactWithoutOverflow(long frequency)
    {
        var ticks = 30L * 86_400 * frequency;

        TimeProviderMonotonicClock.ToNanoseconds(ticks, frequency).Should().Be(30L * 86_400 * 1_000_000_000);
        TimeProviderMonotonicClock.ToNanoseconds(ticks + 1, frequency).Should().BeGreaterThanOrEqualTo(30L * 86_400 * 1_000_000_000);
    }

    [Fact]
    public void NowNs_RealProvider_NeverGoesBackwards()
    {
        var clock = new TimeProviderMonotonicClock(TimeProvider.System);
        var previous = clock.NowNs();
        for (var i = 0; i < 10_000; i++)
        {
            var now = clock.NowNs();
            now.Should().BeGreaterThanOrEqualTo(previous);
            previous = now;
        }
    }
}

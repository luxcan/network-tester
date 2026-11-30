using NetworkTester.Engine.Tests.Support.Timing;
using NetworkTester.Engine.Timing;

namespace NetworkTester.Engine.Tests.Timing;

public sealed class TokenBucketTests
{
    [Fact]
    public void TryTake_AfterIdle_NeverExceedsDepth()
    {
        var clock = new FakeClock();
        var bucket = new TokenBucket(clock, 120, 120);

        clock.AdvanceNs(3_600L * 1_000_000_000);

        bucket.Available.Should().Be(120);
        Enumerable.Range(0, 200).Count(_ => bucket.TryTake(1)).Should().Be(120, "an hour idle still buys one second of burst");
    }

    [Fact]
    public void TryTake_SteadyRate_AdmitsRateWithinOnePercent()
    {
        var clock = new FakeClock();
        var bucket = new TokenBucket(clock, 120, 120);
        while (bucket.TryTake(1))
        {
        }

        var admitted = 0;
        for (var i = 0; i < 2_000 * 10; i++)
        {
            clock.AdvanceNs(500_000);   // 2,000 offers a second for 10 s
            admitted += bucket.TryTake(1) ? 1 : 0;
        }

        admitted.Should().BeCloseTo(1_200, 12);
    }

    [Fact]
    public void TakeLoop_At40Mbps_DeliversRateWithinTwoPercentOverTenSeconds()
    {
        // PRP 10 pacing: bytes at 40 Mbit/s, depth 2 ms, writes of at most the depth, a pacer that is late now and then.
        const long rate = 40_000_000 / 8;
        const long depth = rate * 2 / 1_000;
        var clock = new FakeClock();
        var bucket = new TokenBucket(clock, rate, depth);
        var random = new Random(3);
        long taken = 0;
        var perSecond = new long[10];
        var start = clock.NowNs();
        while (clock.NowNs() - start < 10_000_000_000)
        {
            var wait = bucket.NanosUntilAvailable(1_460);
            clock.AdvanceNs(wait + random.Next(0, 300_000));
            var chunk = Math.Min(depth, bucket.Available);
            bucket.TryTake(chunk).Should().BeTrue();
            taken += chunk;
            var elapsed = clock.NowNs() - start;
            ((double)taken).Should().BeLessThanOrEqualTo(depth + (rate * elapsed / 1e9), "never more than the depth above the line");
            if (elapsed < 10_000_000_000)
            {
                perSecond[elapsed / 1_000_000_000] += chunk;
            }
        }

        perSecond.Skip(1).Should().OnlyContain(b => Math.Abs(b - rate) <= rate * 0.02, "each simulated second within ±2 %");
    }

    [Fact]
    public void Depth_TwoMillisecondsAtRate_CapsBurstAfterIdle()
    {
        const long rate = 400_000_000 / 8;
        const long depth = rate * 2 / 1_000;
        var clock = new FakeClock();
        var bucket = new TokenBucket(clock, rate, depth);
        bucket.TryTake(depth).Should().BeTrue();

        clock.AdvanceNs(1_000_000_000);

        bucket.Available.Should().Be(depth, "after 1 s idle at most 2 ms of the rate (100,000 B at 400 Mbit/s) is available");
        depth.Should().Be(100_000);
    }

    [Fact]
    public void NanosUntilAvailable_Empty_IsTheRefillTime()
    {
        var clock = new FakeClock();
        var bucket = new TokenBucket(clock, 1_000, 10);
        bucket.TryTake(10).Should().BeTrue();

        bucket.NanosUntilAvailable(4).Should().Be(4_000_000);
        clock.AdvanceNs(4_000_000);
        bucket.NanosUntilAvailable(4).Should().Be(0);
        bucket.TryTake(5).Should().BeFalse("only 4 have refilled");
        bucket.TryTake(4).Should().BeTrue();
    }

    [Fact]
    public void Constructor_NonPositiveRate_Throws()
    {
        var clock = new FakeClock();

        var act = () => new TokenBucket(clock, 0, 1);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }
}

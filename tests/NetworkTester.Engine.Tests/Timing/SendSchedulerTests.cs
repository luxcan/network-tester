using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Tests.Support.Timing;
using NetworkTester.Engine.Timing;

namespace NetworkTester.Engine.Tests.Timing;

public sealed class SendSchedulerTests
{
    private const long Ms = 1_000_000;

    [Fact]
    public void WaitNextBatch_Fixed50Pps_SlotsTwentyMillisecondsApart()
    {
        var clock = new FakeClock();
        var origin = clock.NowNs();
        var scheduler = new SendScheduler(clock, new FakePreciseWaiter(clock), ProbeSchedule.Fixed, 50, origin, 1);
        Span<long> due = stackalloc long[8];
        var slots = new List<long>();

        for (var i = 0; i < 5; i++)
        {
            scheduler.WaitNextBatch(due, CancellationToken.None).Should().Be(1);
            slots.Add(due[0] - origin);
        }

        slots.Should().Equal(0, 20 * Ms, 40 * Ms, 60 * Ms, 80 * Ms);
        scheduler.IntervalNs.Should().Be(20 * Ms);
    }

    [Fact]
    public void WaitNextBatch_At1000Pps_ReturnsBatchesWithinOneMillisecond()
    {
        var clock = new FakeClock();
        var origin = clock.NowNs();
        var waiter = new FakePreciseWaiter(clock) { OvershootNs = 3 * Ms };   // a late wake: three slots are already due
        var scheduler = new SendScheduler(clock, waiter, ProbeSchedule.Fixed, 1_000, origin, 1);
        Span<long> due = stackalloc long[64];
        var all = new List<long>();

        while (all.Count < 1_000)
        {
            var count = scheduler.WaitNextBatch(due, CancellationToken.None);
            count.Should().BeGreaterThan(1, "from 500 pps the packets due within 1 ms of a wake go out together");
            var wake = clock.NowNs();
            for (var k = 0; k < count; k++)
            {
                due[k].Should().BeLessThanOrEqualTo(wake + Ms);
                all.Add(due[k]);
            }
        }

        all.Select((slot, i) => slot - origin - (i * Ms)).Should().AllSatisfy(gap => gap.Should().Be(0), "no slot is skipped or repeated");
    }

    [Fact]
    public void WaitNextBatch_At499Pps_NeverBatches()
    {
        var clock = new FakeClock();
        var waiter = new FakePreciseWaiter(clock) { OvershootNs = 50 * Ms };
        var scheduler = new SendScheduler(clock, waiter, ProbeSchedule.Fixed, SendScheduler.BatchingFromPps - 1, clock.NowNs(), 1);
        Span<long> due = stackalloc long[64];

        for (var i = 0; i < 100; i++)
        {
            scheduler.WaitNextBatch(due, CancellationToken.None).Should().Be(1, "batching starts at exactly 500 pps");
        }
    }

    [Fact]
    public void WaitNextBatch_PoissonSeeded_MeanIntervalWithinTwoPercent()
    {
        var first = PoissonSlots(seed: 42);
        var again = PoissonSlots(seed: 42);
        var other = PoissonSlots(seed: 43);

        var gaps = first.Zip(first.Skip(1), (a, b) => b - a).ToList();
        gaps.Average().Should().BeApproximately(20 * Ms, 0.02 * 20 * Ms);
        gaps.Should().Contain(g => g < 10 * Ms).And.Contain(g => g > 40 * Ms, "exponential gaps, not fixed ones");
        again.Should().Equal(first, "the same seed gives the same slots");
        other.Should().NotEqual(first);
    }

    [Fact]
    public void SpinWindowNs_At10Pps_IsOneMillisecond_At1000Pps_IsWholeInterval()
    {
        var clock = new FakeClock();

        new SendScheduler(clock, new FakePreciseWaiter(clock), ProbeSchedule.Fixed, 10, 0, 1).SpinWindowNs.Should().Be(Ms);
        new SendScheduler(clock, new FakePreciseWaiter(clock), ProbeSchedule.Fixed, 1_000, 0, 1).SpinWindowNs.Should().Be(Ms);
        new SendScheduler(clock, new FakePreciseWaiter(clock), ProbeSchedule.Fixed, 5_000, 0, 1).SpinWindowNs.Should().Be(200_000, "min(1 ms, interval): the Spike's rule");
    }

    [Fact]
    public void GetDrift_TwoPercentLateBeyondLimit_CountsThem()
    {
        var clock = new FakeClock();
        var scheduler = new SendScheduler(clock, new FakePreciseWaiter(clock), ProbeSchedule.Fixed, 50, 0, 1);

        for (var i = 0; i < 1_000; i++)
        {
            var drift = i % 50 == 0 ? 5 * Ms : 10_000;   // 2 % at 5 ms, the rest at 10 µs
            scheduler.RecordSent(i * 20 * Ms, (i * 20 * Ms) + drift);
        }

        var stats = scheduler.GetDrift();
        stats.Sent.Should().Be(1_000);
        stats.DriftLimitNs.Should().Be(2 * Ms, "max(10 % of 20 ms, 1 ms)");
        stats.LateCount.Should().Be(20);
        stats.P99DriftNs.Should().Be(5 * Ms, "nearest rank 990 of 1,000 lands in the late 2 %");
        stats.MaxDriftNs.Should().Be(5 * Ms);
    }

    [Fact]
    public void GetDrift_EarlySendsAndFastRates_LimitIsOneMillisecondAndEarlyIsNotLate()
    {
        var clock = new FakeClock();
        var scheduler = new SendScheduler(clock, new FakePreciseWaiter(clock), ProbeSchedule.Fixed, 1_000, 0, 1);

        scheduler.RecordSent(10 * Ms, 9 * Ms);
        scheduler.RecordSent(11 * Ms, 11 * Ms + 900_000);

        var stats = scheduler.GetDrift();
        stats.DriftLimitNs.Should().Be(Ms);
        stats.LateCount.Should().Be(0);
    }

    [Fact]
    public void WaitNextBatch_Cancelled_ReturnsZero()
    {
        var clock = new FakeClock();
        var scheduler = new SendScheduler(clock, new FakePreciseWaiter(clock), ProbeSchedule.Fixed, 50, 0, 1);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        Span<long> due = stackalloc long[4];

        scheduler.WaitNextBatch(due, cancelled.Token).Should().Be(0);
    }

    private static List<long> PoissonSlots(ulong seed)
    {
        var clock = new FakeClock();
        var scheduler = new SendScheduler(clock, new FakePreciseWaiter(clock), ProbeSchedule.Poisson, 50, clock.NowNs(), seed);
        var slots = new List<long>();
        Span<long> due = stackalloc long[1];
        for (var i = 0; i < 10_000; i++)
        {
            scheduler.WaitNextBatch(due, CancellationToken.None);
            slots.Add(due[0]);
        }

        return slots;
    }
}

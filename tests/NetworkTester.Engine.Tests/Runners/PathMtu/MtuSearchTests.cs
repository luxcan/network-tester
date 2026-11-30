using NetworkTester.Engine.Runners.PathMtu;

namespace NetworkTester.Engine.Tests.Runners.PathMtu;

public sealed class MtuSearchTests
{
    private const int Floor = 548;
    private const int Ceiling = 1472;

    [Fact]
    public void Search_CeilingPasses_FinishesAfterTwoSizes()
    {
        var search = new MtuSearch(Floor, Ceiling);

        var sizes = Drive(search, size => MtuTryOutcome.Acked);

        sizes.Should().Equal(Ceiling, Floor);
        search.LargestPassing.Should().Be(Ceiling);
        search.FloorFailed.Should().BeFalse();
    }

    [Fact]
    public void Search_CapAt1372_FindsExactly1372()
    {
        var search = new MtuSearch(Floor, Ceiling);

        var sizes = Drive(search, size => size <= 1372 ? MtuTryOutcome.Acked : MtuTryOutcome.TimedOut);

        search.LargestPassing.Should().Be(1372);
        sizes.Should().HaveCountLessThanOrEqualTo(3 + (int)Math.Ceiling(Math.Log2(Ceiling - Floor)), "ceiling, floor, then a binary search over 924 sizes");
        sizes.Should().OnlyHaveUniqueItems("no size is probed twice");
        search.IcmpSeen.Should().BeFalse();
        search.LocalCacheBytes.Should().BeNull();
    }

    [Fact]
    public void Search_FloorFails_StopsWithFloorFailed()
    {
        var search = new MtuSearch(Floor, Ceiling);

        var sizes = Drive(search, size => MtuTryOutcome.TimedOut);

        sizes.Should().Equal(Ceiling, Floor);
        search.FloorFailed.Should().BeTrue();
        search.LargestPassing.Should().BeNull();
        search.NextSize.Should().BeNull("no further sizes");
    }

    [Fact]
    public void Report_LocalMessageSizeAbove1400_RecordsCacheAndNoIcmp()
    {
        var search = new MtuSearch(Floor, Ceiling);

        Drive(search, size => size > 1400 ? MtuTryOutcome.LocalMessageSize : MtuTryOutcome.Acked);

        search.LargestPassing.Should().Be(1400);
        search.LocalCacheBytes.Should().Be(1400, "the cache is the largest size the OS lets out, here the largest passing");
        search.IcmpSeen.Should().BeFalse("no size timed out before the local refusals");
    }

    [Fact]
    public void Report_TimeoutThenLocalMessageSizeAtOrBelow_IcmpSeen()
    {
        var search = new MtuSearch(Floor, Ceiling);

        // The first oversized probe dies on the path; the ICMP it caused lowers the OS cache, so the next one is refused here.
        var icmpArrived = false;
        Drive(search, size =>
        {
            if (size <= 1400)
            {
                return MtuTryOutcome.Acked;
            }

            if (!icmpArrived)
            {
                icmpArrived = true;
                return MtuTryOutcome.TimedOut;
            }

            return MtuTryOutcome.LocalMessageSize;
        });

        search.IcmpSeen.Should().BeTrue("M-14: a time-out followed by a local refusal at or below it");
        search.LargestPassing.Should().Be(1400);
    }

    [Fact]
    public void Report_OnlyTimeouts_BlackholedNotIcmp()
    {
        var search = new MtuSearch(Floor, Ceiling);

        Drive(search, size => size <= 1372 ? MtuTryOutcome.Acked : MtuTryOutcome.TimedOut);

        search.IcmpSeen.Should().BeFalse("oversized probes were blackholed");
        search.LocalCacheBytes.Should().BeNull();
    }

    [Fact]
    public void Report_SizeOutsideTheRange_Throws()
    {
        var search = new MtuSearch(Floor, Ceiling);

        var below = () => search.Report(Floor - 1, MtuTryOutcome.Acked);
        var above = () => search.Report(Ceiling + 1, MtuTryOutcome.Acked);

        below.Should().Throw<ArgumentOutOfRangeException>();
        above.Should().Throw<ArgumentOutOfRangeException>();
    }

    private static List<int> Drive(MtuSearch search, Func<int, MtuTryOutcome> path)
    {
        var sizes = new List<int>();
        while (search.NextSize is { } size)
        {
            sizes.Add(size);
            sizes.Count.Should().BeLessThan(50, "the search must end");
            search.Report(size, path(size));
        }

        return sizes;
    }
}

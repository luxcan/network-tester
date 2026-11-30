using NetworkTester.Engine.Platform;
using NetworkTester.Engine.Tests.Support.Timing;

namespace NetworkTester.Engine.Tests.Support.Fakes;

public sealed class PlatformFakeTests
{
    [Fact]
    public void FakePortableLocationCheck_Check_RecordsFolderAndReturnsResult()
    {
        var fake = new FakePortableLocationCheck { Result = new LocationCheckResult(LocationCheckKind.NetworkShare, "share") };

        fake.Check("app").Should().Be(fake.Result);
        fake.Checked.Should().Equal("app");
    }

    [Fact]
    public void FakeLocalSystemInfo_Default_HasOneAddressAndNoExclusions()
    {
        var fake = new FakeLocalSystemInfo();

        fake.LocalIPv4Addresses().Should().ContainSingle();
        fake.ExcludedPortRanges().Should().BeEmpty();
    }

    [Fact]
    public void FakePreciseWaiter_WaitUntil_MovesTheFakeClockToTheTarget()
    {
        var clock = new FakeClock();
        using var waiter = new FakePreciseWaiter(clock) { OvershootNs = 1_000 };
        var target = clock.NowNs() + 20_000_000;

        waiter.WaitUntil(target, CancellationToken.None);

        clock.NowNs().Should().Be(target + 1_000);
        waiter.Waits.Should().Be(1);
    }

    [Fact]
    public void FakeKeepAwake_AcquireAndDispose_CountsWhatIsHeld()
    {
        var fake = new FakeKeepAwake();

        var held = fake.Acquire("measuring");
        fake.Held.Should().Be(1);
        held.Dispose();
        held.Dispose();

        fake.Held.Should().Be(0);
        fake.Acquired.Should().Be(1);
    }
}

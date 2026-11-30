using NetworkTester.Domain.Runs;
using NetworkTester.Engine.Sessions;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Sessions;

public sealed class HeavyLeaseTests
{
    private static readonly BusyInfo s_holder = new("r.singh", "Branch-03", default);

    [Fact]
    public void HeavyLease_Expired_IsFreeAgain()
    {
        var time = TestTimes.NewFakeTime();
        var lease = new HeavyLease(time);
        var run = RunId.New();

        lease.TryAcquire(run, s_holder, TimeSpan.FromSeconds(20)).Should().BeTrue();
        lease.Holder!.UntilUtc.Should().Be(TestTimes.Start + TimeSpan.FromSeconds(30), "expiry = granted + 10 s (P-9.2)");
        lease.TryAcquire(RunId.New(), s_holder, TimeSpan.FromSeconds(5)).Should().BeFalse();
        time.Advance(TimeSpan.FromSeconds(30));

        lease.Holder.Should().BeNull();
        lease.TryAcquire(RunId.New(), s_holder, TimeSpan.FromSeconds(5)).Should().BeTrue();
    }

    [Fact]
    public void HeavyLease_ReleaseOtherRun_KeepsLease()
    {
        var lease = new HeavyLease(TestTimes.NewFakeTime());
        var run = RunId.New();
        lease.TryAcquire(run, s_holder, TimeSpan.FromSeconds(20));

        lease.Release(RunId.New());

        lease.Holder.Should().NotBeNull();
        lease.Holder!.UserName.Should().Be("r.singh");
        lease.TryAcquire(run, s_holder, TimeSpan.FromSeconds(20)).Should().BeTrue("the holding run may take it again for its next heavy phase");
        lease.Release(run);
        lease.Holder.Should().BeNull();
    }
}

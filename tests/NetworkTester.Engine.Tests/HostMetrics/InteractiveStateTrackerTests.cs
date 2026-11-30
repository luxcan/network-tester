using NetworkTester.Engine.HostMetrics;
using NetworkTester.Engine.Tests.Support.Timing;

namespace NetworkTester.Engine.Tests.HostMetrics;

public sealed class InteractiveStateTrackerTests
{
    private const long Second = 1_000_000_000;

    [Fact]
    public void WasMinimisedOrLockedSince_RestoredBeforeRunStart_False()
    {
        var clock = new FakeClock();
        var tracker = new InteractiveStateTracker(clock);
        tracker.ReportMinimised(true);
        clock.AdvanceNs(Second);
        tracker.ReportMinimised(false);
        clock.AdvanceNs(Second);

        tracker.WasMinimisedOrLockedSince(clock.NowNs(), out var minimised, out var locked).Should().BeFalse();
        minimised.Should().BeFalse();
        locked.Should().BeFalse();
    }

    [Fact]
    public void WasMinimisedOrLockedSince_StillMinimised_True()
    {
        var clock = new FakeClock();
        var tracker = new InteractiveStateTracker(clock);
        tracker.ReportMinimised(true);
        clock.AdvanceNs(10 * Second);

        tracker.WasMinimisedOrLockedSince(clock.NowNs(), out var minimised, out _).Should().BeTrue();
        minimised.Should().BeTrue();
    }

    [Fact]
    public void PollLocked_UnlockedAfterLongPause_DatesTheLockToItsLastPoll()
    {
        var clock = new FakeClock();
        var tracker = new InteractiveStateTracker(clock);
        tracker.PollLocked(true, clock.NowNs());
        clock.AdvanceNs(60 * Second);
        var runStart = clock.NowNs();

        tracker.PollLocked(false, clock.NowNs());

        tracker.WasMinimisedOrLockedSince(runStart, out _, out var locked).Should().BeFalse("the lock was last seen a minute before this run started");
        locked.Should().BeFalse();
    }
}

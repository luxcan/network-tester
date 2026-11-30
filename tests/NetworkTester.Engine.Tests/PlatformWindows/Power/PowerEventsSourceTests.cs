using Microsoft.Extensions.Logging.Abstractions;
using NetworkTester.Engine.Platform;
using NetworkTester.Platform.Windows.Power;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.PlatformWindows.Power;

/// <summary>Windows' suspend / resume and lock events (PRP 14): a smoke test of the registration and the lock poll.</summary>
public sealed class PowerEventsSourceTests
{
    [Fact]
    public void PowerEventsSource_ConstructDispose_DoesNotThrowOrLeak()
    {
        for (var i = 0; i < 20; i++)
        {
            var source = new PowerEventsSource(TimeProvider.System, NullLogger<PowerEventsSource>.Instance);
            source.PowerEvent += (_, _) => { };
            source.Dispose();
            source.Dispose();
        }

        var after = new PowerEventsSource(TimeProvider.System, NullLogger<PowerEventsSource>.Instance);
        after.Dispose();
        after.PollLock();
    }

    [Fact]
    public void PowerEventsSource_LockChanges_RaiseLockedThenUnlockedOnce()
    {
        var locked = false;
        var time = TestTimes.NewFakeTime();
        using var source = new PowerEventsSource(time, NullLogger<PowerEventsSource>.Instance, () => locked);
        var kinds = new List<PowerEventKind>();
        source.PowerEvent += (_, e) => kinds.Add(e.Kind);

        locked = true;
        time.Advance(TimeSpan.FromSeconds(1));
        time.Advance(TimeSpan.FromSeconds(1));
        locked = false;
        time.Advance(TimeSpan.FromSeconds(1));

        kinds.Should().Equal(PowerEventKind.Locked, PowerEventKind.Unlocked);
    }
}

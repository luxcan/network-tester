using Microsoft.Extensions.Time.Testing;
using NetworkTester.Engine.Timing;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Support.Timing;

/// <summary>
/// An <see cref="IMonotonicClock"/> the test drives (PRP 22 Stage B): the real <see cref="TimeProviderMonotonicClock"/>
/// over a <see cref="FakeTimeProvider"/>, so the conversion under test is the production one. 100 ns resolution.
/// </summary>
internal sealed class FakeClock : IMonotonicClock
{
    private readonly TimeProviderMonotonicClock _clock;

    public FakeClock()
        : this(TestTimes.NewFakeTime())
    {
    }

    public FakeClock(FakeTimeProvider time)
    {
        Time = time;
        _clock = new TimeProviderMonotonicClock(time);
    }

    public FakeTimeProvider Time { get; }

    public long NowNs() => _clock.NowNs();

    /// <summary>Moves the clock on by at least <paramref name="ns"/> (rounded up to the provider's 100 ns ticks).</summary>
    public void AdvanceNs(long ns)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(ns);
        Time.Advance(TimeSpan.FromTicks((ns + TimeSpan.NanosecondsPerTick - 1) / TimeSpan.NanosecondsPerTick));
    }

    /// <summary>Moves the clock to <paramref name="targetNs"/> when it is behind it.</summary>
    public void AdvanceTo(long targetNs)
    {
        var behind = targetNs - NowNs();
        if (behind > 0)
        {
            AdvanceNs(behind);
        }
    }
}

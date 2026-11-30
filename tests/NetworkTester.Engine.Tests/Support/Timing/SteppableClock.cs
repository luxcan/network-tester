using Microsoft.Extensions.Time.Testing;
using NetworkTester.Engine.Timing;

namespace NetworkTester.Engine.Tests.Support.Timing;

/// <summary>
/// A monotonic clock over a <see cref="FakeTimeProvider"/> whose wall clock can be stepped (PRP 12): <see cref="StepWall"/>
/// moves the provider's wall clock (and fires its timers) while this monotonic clock stays where it was, as a real
/// wall-clock step does to the Stopwatch.
/// </summary>
internal sealed class SteppableClock(FakeTimeProvider time) : IMonotonicClock
{
    private readonly TimeProviderMonotonicClock _inner = new(time);
    private long _heldNs;

    public FakeTimeProvider Time { get; } = time;

    public long NowNs() => _inner.NowNs() - Interlocked.Read(ref _heldNs);

    /// <summary>A forward wall-clock step of <paramref name="step"/>: the monotonic clock does not move.</summary>
    public void StepWall(TimeSpan step)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(step, TimeSpan.Zero);
        Interlocked.Add(ref _heldNs, step.Ticks * TimeSpan.NanosecondsPerTick);
        Time.Advance(step);
    }
}

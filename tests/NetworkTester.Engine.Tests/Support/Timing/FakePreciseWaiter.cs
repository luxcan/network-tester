using NetworkTester.Engine.Platform;

namespace NetworkTester.Engine.Tests.Support.Timing;

/// <summary>
/// An <see cref="IPreciseWaiter"/> that never blocks (PRP 22 Stage B): it moves the <see cref="FakeClock"/> to the target
/// (plus <see cref="OvershootNs"/>, a late wake), or leaves time alone when <see cref="AdvancesClock"/> is false.
/// </summary>
internal sealed class FakePreciseWaiter(FakeClock clock) : IPreciseWaiter
{
    public long OvershootNs { get; init; }

    public bool AdvancesClock { get; init; } = true;

    public int Waits { get; private set; }

    public bool Disposed { get; private set; }

    public void WaitUntil(long targetNs, CancellationToken ct)
    {
        Waits++;
        if (AdvancesClock && !ct.IsCancellationRequested)
        {
            clock.AdvanceTo(targetNs + OvershootNs);
        }
    }

    public void Dispose() => Disposed = true;
}

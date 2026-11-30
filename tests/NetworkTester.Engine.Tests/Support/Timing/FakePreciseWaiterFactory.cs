using NetworkTester.Engine.Platform;

namespace NetworkTester.Engine.Tests.Support.Timing;

/// <summary>Hands out <see cref="FakePreciseWaiter"/>s on one <see cref="FakeClock"/> and records the spin windows asked for.</summary>
internal sealed class FakePreciseWaiterFactory(FakeClock clock) : IPreciseWaiterFactory
{
    public bool HighResolution { get; init; } = true;

    public bool AdvancesClock { get; init; } = true;

    public List<long> SpinWindows { get; } = [];

    public IPreciseWaiter Create(long spinWindowNs)
    {
        lock (SpinWindows)
        {
            SpinWindows.Add(spinWindowNs);
        }

        return new FakePreciseWaiter(clock) { AdvancesClock = AdvancesClock };
    }
}

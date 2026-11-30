namespace NetworkTester.Engine.Platform;

/// <summary>Creates one <see cref="IPreciseWaiter"/> per dedicated measurement thread (contracts.md gap C-G3).</summary>
public interface IPreciseWaiterFactory
{
    /// <summary>
    /// True when the timer is a high-resolution one (Windows 10 1803+); false = a normal timer with a wider spin.
    /// Advertised as <c>hires-timer</c> in Hello / HelloAck (protocol.md P-6).
    /// </summary>
    bool HighResolution { get; }

    /// <summary>A waiter that spins the last <paramref name="spinWindowNs"/> (at least) before each target.</summary>
    IPreciseWaiter Create(long spinWindowNs);
}

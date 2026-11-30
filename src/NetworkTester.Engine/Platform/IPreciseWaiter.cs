namespace NetworkTester.Engine.Platform;

/// <summary>
/// Precise pacing on a dedicated thread (PRP 09, FEATURES 2.3.0): a high-resolution waitable timer to just before the
/// target, then a spin. One instance per thread; it owns a timer handle.
/// </summary>
public interface IPreciseWaiter : IDisposable
{
    /// <summary>
    /// Blocks until monotonic time (<c>IMonotonicClock.NowNs</c>) reaches <paramref name="targetNs"/>, or returns early
    /// once <paramref name="ct"/> is cancelled (noticed within 50 ms); the caller checks the token after the return.
    /// </summary>
    void WaitUntil(long targetNs, CancellationToken ct);
}

namespace NetworkTester.Engine.Timing;

/// <summary>
/// Monotonic time in nanoseconds for intervals (CLAUDE.md § Measurement): never wall clock, never raw ticks across
/// machines. PRP 08 owns the interface (the session seams use it); PRP 09 implements it.
/// </summary>
public interface IMonotonicClock
{
    long NowNs();
}

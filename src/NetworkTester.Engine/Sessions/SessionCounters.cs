namespace NetworkTester.Engine.Sessions;

/// <summary>Per-session drop and rebind counts kept by the data ports (P-12.2, P-12.3); thread-safe, allocation-free.</summary>
public sealed class SessionCounters
{
    private long _droppedBadMac;
    private long _droppedRateLimited;
    private long _natRebinds;

    public long DroppedBadMac => Volatile.Read(ref _droppedBadMac);

    public long DroppedRateLimited => Volatile.Read(ref _droppedRateLimited);

    public long NatRebinds => Volatile.Read(ref _natRebinds);

    public void CountBadMac() => Interlocked.Increment(ref _droppedBadMac);

    public void CountRateLimited() => Interlocked.Increment(ref _droppedRateLimited);

    public void CountNatRebind() => Interlocked.Increment(ref _natRebinds);
}

namespace NetworkTester.Engine.HostMetrics;

/// <summary>
/// The bytes this app itself moved on the network as test traffic (contracts gap C-G8, PRP 10; PRP 13 subtracts them
/// from the NIC counters for "other traffic"). One per engine, cumulative since start: a reader takes two snapshots and
/// subtracts. Runners and responders add a second's totals at a time, never per packet, as bytes on the card: payload
/// plus the estimated headers (<see cref="WireOverhead"/>, PRP 13 G6). Thread-safe.
/// </summary>
public sealed class TestTrafficMeter
{
    private long _in;
    private long _out;

    /// <summary>Bytes received by a test socket, headers included.</summary>
    public void AddIn(long bytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(bytes);
        Interlocked.Add(ref _in, bytes);
    }

    /// <summary>Bytes sent by a test socket, headers included.</summary>
    public void AddOut(long bytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(bytes);
        Interlocked.Add(ref _out, bytes);
    }

    public TestTrafficSnapshot Snapshot() => new(Interlocked.Read(ref _in), Interlocked.Read(ref _out));
}

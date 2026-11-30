using NetworkTester.Engine.Platform;

namespace NetworkTester.Engine.Tests.Support.Fakes;

/// <summary>Counts the opt-outs instead of calling Windows (PRP 22 T-9).</summary>
internal sealed class FakeProcessTimingPolicy : IProcessTimingPolicy
{
    private int _process;
    private int _threads;

    public int ProcessOptOuts => Volatile.Read(ref _process);

    public int ThreadOptOuts => Volatile.Read(ref _threads);

    public void OptOutOfPowerThrottling() => Interlocked.Increment(ref _process);

    public void OptOutCurrentThread() => Interlocked.Increment(ref _threads);
}

using NetworkTester.Engine.Platform;

namespace NetworkTester.Engine.Tests.Support.Fakes;

/// <summary>Records keep-awake requests and how many are held now (PRP 22 T-9).</summary>
internal sealed class FakeKeepAwake : IKeepAwake
{
    private int _held;
    private int _acquired;

    public int Held => Volatile.Read(ref _held);

    public int Acquired => Volatile.Read(ref _acquired);

    public IDisposable Acquire(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        Interlocked.Increment(ref _acquired);
        Interlocked.Increment(ref _held);
        return new Release(this);
    }

    private sealed class Release(FakeKeepAwake owner) : IDisposable
    {
        private int _done;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _done, 1) == 0)
            {
                Interlocked.Decrement(ref owner._held);
            }
        }
    }
}

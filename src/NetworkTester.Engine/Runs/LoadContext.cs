using NetworkTester.Domain.Specs;

namespace NetworkTester.Engine.Runs;

/// <summary>One run's <see cref="ILoadContext"/>: a volatile current direction and the closed spans (PRP 10 drives it).</summary>
internal sealed class LoadContext : ILoadContext
{
    private const int Idle = -1;

    private readonly Lock _lock = new();
    private readonly List<LoadedSpan> _spans = [];
    private int _current = Idle;
    private long _fromNs;

    public TestDirection? CurrentLoad => Volatile.Read(ref _current) is var current and >= 0 ? (TestDirection)current : null;

    public IReadOnlyList<LoadedSpan> Spans
    {
        get
        {
            lock (_lock)
            {
                return [.. _spans];
            }
        }
    }

    /// <summary>A direction already loading is closed at <paramref name="fromNs"/> first.</summary>
    public void MarkLoaded(TestDirection direction, long fromNs)
    {
        lock (_lock)
        {
            CloseOpenSpan(fromNs);
            _fromNs = fromNs;
            Volatile.Write(ref _current, (int)direction);
        }
    }

    public void MarkIdle(long atNs)
    {
        lock (_lock)
        {
            CloseOpenSpan(atNs);
        }
    }

    private void CloseOpenSpan(long atNs)
    {
        if (_current == Idle)
        {
            return;
        }

        _spans.Add(new LoadedSpan(_fromNs, Math.Max(_fromNs, atNs), (TestDirection)_current));
        Volatile.Write(ref _current, Idle);
    }
}

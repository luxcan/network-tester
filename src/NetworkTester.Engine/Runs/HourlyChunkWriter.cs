using NetworkTester.Domain.Runs;

namespace NetworkTester.Engine.Runs;

/// <summary>
/// Collects one kind of raw sample into hourly chunks (FEATURES 2.5: never one row per probe): chunk index =
/// whole hours since the run started; a chunk is handed back when the next sample falls in a later hour, and by
/// <see cref="Flush"/> at the end of the run or at Stop. Start / end UTC = the first / last sample's time.
/// </summary>
internal sealed class HourlyChunkWriter<T>(RunId run, SampleChunkKind kind, DateTimeOffset runStartUtc, Func<IReadOnlyList<T>, byte[]> encode)
{
    private readonly List<T> _items = [];
    private int _index = -1;
    private DateTimeOffset _firstUtc;
    private DateTimeOffset _lastUtc;

    /// <summary>Adds samples taken at <paramref name="atUtc"/>; returns the previous hour's chunk when this starts a new hour.</summary>
    public SampleChunk? Add(IEnumerable<T> items, DateTimeOffset atUtc)
    {
        ArgumentNullException.ThrowIfNull(items);
        var index = Math.Max(0, (int)Math.Floor((atUtc - runStartUtc).TotalHours));
        SampleChunk? finished = null;
        if (index != _index)
        {
            finished = Flush();
            _index = index;
            _firstUtc = atUtc;
        }

        _items.AddRange(items);
        _lastUtc = atUtc;
        return finished;
    }

    /// <summary>The chunk in progress, or null when it is empty.</summary>
    public SampleChunk? Flush()
    {
        if (_items.Count == 0)
        {
            return null;
        }

        var chunk = new SampleChunk(run, kind, _index, _firstUtc, _lastUtc, _items.Count, encode(_items));
        _items.Clear();
        return chunk;
    }
}

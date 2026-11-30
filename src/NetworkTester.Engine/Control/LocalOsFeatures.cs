namespace NetworkTester.Engine.Control;

/// <summary>
/// The OS feature strings this device sends in Hello / HelloAck (protocol.md P-6): what it can measure on this OS, so
/// the peer degrades explicitly. Thread-safe. PRP 09 adds <c>hires-timer</c>; TTL/TOS and TCP_INFO come with their
/// receive paths (PRPs 10, Phase 2).
/// </summary>
internal sealed class LocalOsFeatures
{
    private readonly Lock _lock = new();
    private readonly SortedSet<string> _features = new(StringComparer.Ordinal);

    public void Add(string feature)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(feature);
        lock (_lock)
        {
            _features.Add(feature);
        }
    }

    public IReadOnlyList<string> Snapshot()
    {
        lock (_lock)
        {
            return [.. _features];
        }
    }
}

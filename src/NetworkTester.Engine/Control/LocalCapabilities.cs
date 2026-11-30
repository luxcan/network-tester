namespace NetworkTester.Engine.Control;

/// <summary>
/// The capability strings this device sends in Hello / HelloAck (protocol.md P-6). Thread-safe. PRP 07 adds none:
/// <c>peer-link-v1</c> is PRP 08's, the test kinds 09–11's, <c>clock-v1</c> 12's, <c>host-metrics-v1</c> 13's,
/// <c>reachability-v1</c> 20's.
/// </summary>
internal sealed class LocalCapabilities
{
    private readonly Lock _lock = new();
    private readonly SortedSet<string> _capabilities = new(StringComparer.Ordinal);

    public void Add(string capability)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(capability);
        lock (_lock)
        {
            _capabilities.Add(capability);
        }
    }

    public IReadOnlyList<string> Snapshot()
    {
        lock (_lock)
        {
            return [.. _capabilities];
        }
    }
}

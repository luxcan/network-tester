using NetworkTester.Domain.Runs;

namespace NetworkTester.Engine.Sessions;

/// <summary>
/// Heavy tests this device granted in the last hour (P-9.1, G15): seeded at start from the stored responder copies,
/// then counted in memory, so a restart does not reset the cap. One per run.
/// </summary>
internal sealed class HeavyTestCounter(TimeProvider time)
{
    private static readonly TimeSpan s_window = TimeSpan.FromHours(1);

    private readonly Lock _lock = new();
    private readonly Dictionary<RunId, DateTimeOffset> _granted = [];

    public void Seed(IEnumerable<(RunId Run, DateTimeOffset StartedUtc)> runs)
    {
        ArgumentNullException.ThrowIfNull(runs);
        lock (_lock)
        {
            foreach (var (run, started) in runs)
            {
                _granted.TryAdd(run, started);
            }
        }
    }

    public void Record(RunId run)
    {
        lock (_lock)
        {
            _granted.TryAdd(run, time.GetUtcNow());
        }
    }

    /// <summary>Heavy runs granted in the last hour, other than <paramref name="except"/> (a run's second heavy phase is the same test).</summary>
    public int CountInLastHour(RunId? except = null)
    {
        var since = time.GetUtcNow() - s_window;
        lock (_lock)
        {
            foreach (var old in _granted.Where(g => g.Value <= since).Select(g => g.Key).ToList())
            {
                _granted.Remove(old);
            }

            return _granted.Count(g => g.Key != except);
        }
    }
}

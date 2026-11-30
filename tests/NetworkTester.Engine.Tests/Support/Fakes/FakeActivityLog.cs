using NetworkTester.Domain.Activity;
using NetworkTester.Engine.Persistence;

namespace NetworkTester.Engine.Tests.Support.Fakes;

/// <summary>An in-memory <see cref="IActivityLog"/>; <see cref="WaitForAsync"/> awaits a row instead of sleeping (PRP 22 T-5).</summary>
internal sealed class FakeActivityLog : IActivityLog
{
    private readonly Lock _lock = new();
    private readonly List<ActivityEntry> _entries = [];
    private readonly List<ActivityQuery> _queries = [];
    private readonly List<(Func<ActivityEntry, bool> Match, TaskCompletionSource<ActivityEntry> Done)> _waiters = [];

    public IReadOnlyList<ActivityEntry> Entries
    {
        get
        {
            lock (_lock)
            {
                return [.. _entries];
            }
        }
    }

    /// <summary>Every query asked, oldest first (the Activity tab's filters, PRP 19).</summary>
    public IReadOnlyList<ActivityQuery> Queries
    {
        get
        {
            lock (_lock)
            {
                return [.. _queries];
            }
        }
    }

    public Task AppendAsync(ActivityEntry entry, CancellationToken ct)
    {
        // As the EF Core store: a cancelled token writes nothing.
        ct.ThrowIfCancellationRequested();
        List<TaskCompletionSource<ActivityEntry>> done = [];
        lock (_lock)
        {
            _entries.Add(entry with { Id = _entries.Count + 1 });
            foreach (var waiter in _waiters.Where(w => w.Match(entry)).ToList())
            {
                _waiters.Remove(waiter);
                done.Add(waiter.Done);
            }
        }

        foreach (var waiter in done)
        {
            waiter.TrySetResult(entry);
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<ActivityEntry>> QueryAsync(ActivityQuery query, CancellationToken ct)
    {
        lock (_lock)
        {
            _queries.Add(query);
            return Task.FromResult<IReadOnlyList<ActivityEntry>>([.. _entries
                .Where(e => (query.Kind is null || e.Kind == query.Kind) && (query.PeerId is null || e.PeerId == query.PeerId))
                .Where(e => e.Utc >= query.FromUtc && e.Utc < query.ToUtc)
                .OrderByDescending(e => e.Utc)
                .Take(query.Limit)]);
        }
    }

    /// <summary>The first row (already written or still to come) matching <paramref name="match"/>.</summary>
    public Task<ActivityEntry> WaitForAsync(Func<ActivityEntry, bool> match)
    {
        lock (_lock)
        {
            if (_entries.FirstOrDefault(match) is { } existing)
            {
                return Task.FromResult(existing);
            }

            var done = new TaskCompletionSource<ActivityEntry>(TaskCreationOptions.RunContinuationsAsynchronously);
            _waiters.Add((match, done));
            return done.Task;
        }
    }
}

using System.Runtime.CompilerServices;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Engine.Persistence;

namespace NetworkTester.Engine.Tests.Support.Fakes;

/// <summary>
/// An in-memory <see cref="IRunStore"/> with Storage's semantics (PRP 05): a chunk is upserted by (run, kind, index),
/// per-packet kinds are skipped while the gate is paused, orphans skip Monitoring and end at their last chunk.
/// <see cref="WaitForAsync"/> awaits a saved run instead of sleeping (PRP 22 T-5).
/// </summary>
internal sealed class InMemoryRunStore(IRawSampleGate? gate = null) : IRunStore
{
    private static readonly HashSet<SampleChunkKind> s_perPacket =
        [SampleChunkKind.Echo, SampleChunkKind.Connect, SampleChunkKind.Mtu, SampleChunkKind.ResponderReport];

    private readonly Lock _lock = new();
    private readonly Dictionary<RunId, Run> _runs = [];
    private readonly Dictionary<(RunId Run, SampleChunkKind Kind, int Index), SampleChunk> _chunks = [];
    private readonly List<(Func<Run, bool> Match, TaskCompletionSource<Run> Done)> _waiters = [];

    public IReadOnlyList<Run> Runs
    {
        get
        {
            lock (_lock)
            {
                return [.. _runs.Values];
            }
        }
    }

    public IReadOnlyList<SampleChunk> Chunks
    {
        get
        {
            lock (_lock)
            {
                return [.. _chunks.Values];
            }
        }
    }

    public Task CreateAsync(Run run, CancellationToken ct)
    {
        Store(run, create: true);
        return Task.CompletedTask;
    }

    public Task SaveAsync(Run run, CancellationToken ct)
    {
        Store(run, create: false);
        return Task.CompletedTask;
    }

    public Task AppendChunkAsync(SampleChunk chunk, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(chunk);
        if (s_perPacket.Contains(chunk.Kind) && gate is { KeepRawSamples: false })
        {
            return Task.CompletedTask;
        }

        lock (_lock)
        {
            _chunks[(chunk.RunId, chunk.Kind, chunk.ChunkIndex)] = chunk;
        }

        return Task.CompletedTask;
    }

    public Task<Run?> GetAsync(RunId id, CancellationToken ct)
    {
        lock (_lock)
        {
            return Task.FromResult(_runs.GetValueOrDefault(id));
        }
    }

    public async IAsyncEnumerable<SampleChunk> ReadChunksAsync(RunId id, SampleChunkKind kind, [EnumeratorCancellation] CancellationToken ct)
    {
        List<SampleChunk> chunks;
        lock (_lock)
        {
            chunks = [.. _chunks.Values.Where(c => c.RunId == id && c.Kind == kind).OrderBy(c => c.ChunkIndex)];
        }

        foreach (var chunk in chunks)
        {
            await Task.Yield();
            yield return chunk;
        }
    }

    public Task<IReadOnlyList<RunListItem>> ListForPeerAsync(DeviceId peerId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct)
    {
        lock (_lock)
        {
            return Task.FromResult<IReadOnlyList<RunListItem>>([.. _runs.Values
                .Where(r => r.PeerId == peerId && r.StartedUtc >= fromUtc && r.StartedUtc < toUtc && r.Profile != ProfileKind.Monitoring)
                .OrderByDescending(r => r.StartedUtc)
                .Select(RunListItem.From)]);
        }
    }

    public Task<int> MarkOrphansFailedAsync(Func<Run, string> reason, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(reason);
        List<Run> ended = [];
        lock (_lock)
        {
            foreach (var run in _runs.Values.Where(r => r.Outcome.State == RunState.Running && r.Profile != ProfileKind.Monitoring).ToList())
            {
                var lastChunk = _chunks.Values.Where(c => c.RunId == run.Id).Select(c => (DateTimeOffset?)c.EndUtc).Max();
                var failed = run with { Outcome = RunOutcome.Failed(reason(run)), EndedUtc = lastChunk ?? run.StartedUtc };
                _runs[run.Id] = failed;
                ended.Add(failed);
            }
        }

        foreach (var run in ended)
        {
            Notify(run);
        }

        return Task.FromResult(ended.Count);
    }

    public Task SaveNotesAsync(RunId id, string? label, string? notes, CancellationToken ct)
    {
        lock (_lock)
        {
            var run = _runs.GetValueOrDefault(id) ?? throw new KeyNotFoundException($"No run {id}.");
            _runs[id] = run with { Label = label, Notes = notes };
        }

        return Task.CompletedTask;
    }

    /// <summary>The first stored state of a run (already saved or still to come) matching <paramref name="match"/>.</summary>
    public Task<Run> WaitForAsync(Func<Run, bool> match)
    {
        lock (_lock)
        {
            if (_runs.Values.FirstOrDefault(match) is { } existing)
            {
                return Task.FromResult(existing);
            }

            var done = new TaskCompletionSource<Run>(TaskCreationOptions.RunContinuationsAsynchronously);
            _waiters.Add((match, done));
            return done.Task;
        }
    }

    private void Store(Run run, bool create)
    {
        ArgumentNullException.ThrowIfNull(run);
        lock (_lock)
        {
            if (create && _runs.ContainsKey(run.Id))
            {
                throw new InvalidOperationException($"Run {run.Id} already exists.");
            }

            if (!create && !_runs.ContainsKey(run.Id))
            {
                throw new KeyNotFoundException($"Run {run.Id} was never created.");
            }

            _runs[run.Id] = run;
        }

        Notify(run);
    }

    private void Notify(Run run)
    {
        List<TaskCompletionSource<Run>> done = [];
        lock (_lock)
        {
            foreach (var waiter in _waiters.Where(w => w.Match(run)).ToList())
            {
                _waiters.Remove(waiter);
                done.Add(waiter.Done);
            }
        }

        foreach (var waiter in done)
        {
            waiter.TrySetResult(run);
        }
    }
}

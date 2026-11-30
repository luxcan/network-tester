using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Runs;

namespace NetworkTester.Engine.Persistence;

public interface IRunStore
{
    /// <summary>Stores a new run (State = Running).</summary>
    Task CreateAsync(Run run, CancellationToken ct);

    /// <summary>Phases, summary, outcome: the whole run as it stands.</summary>
    Task SaveAsync(Run run, CancellationToken ct);

    /// <summary>Honours <see cref="IRawSampleGate"/>; never throws for a full disk.</summary>
    Task AppendChunkAsync(SampleChunk chunk, CancellationToken ct);

    Task<Run?> GetAsync(RunId id, CancellationToken ct);

    /// <summary>The run's chunks of one kind in chunk order.</summary>
    IAsyncEnumerable<SampleChunk> ReadChunksAsync(RunId id, SampleChunkKind kind, CancellationToken ct);

    /// <summary>Runs started in [from, to), newest first; never Profile = Monitoring.</summary>
    Task<IReadOnlyList<RunListItem>> ListForPeerAsync(DeviceId peerId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct);

    /// <summary>Every Running row becomes Failed with the reason; skips Profile = Monitoring. Returns the count.</summary>
    Task<int> MarkOrphansFailedAsync(Func<Run, string> reason, CancellationToken ct);

    /// <summary>The only edit after the fact.</summary>
    Task SaveNotesAsync(RunId id, string? label, string? notes, CancellationToken ct);
}

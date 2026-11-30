using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NetworkTester.Domain.Badges;
using NetworkTester.Domain.Clock;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Findings;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Specs;
using NetworkTester.Domain.Verdicts;
using NetworkTester.Engine.Persistence;
using NetworkTester.Storage.Entities;
using NetworkTester.Storage.Maintenance;

namespace NetworkTester.Storage.Stores;

/// <summary>
/// Runs and their sample chunks. The Domain records live in JSON columns; the summary columns are copies for list
/// queries. A full disk never throws out of <see cref="AppendChunkAsync"/> (FEATURES 2.5).
/// </summary>
public sealed partial class RunStore(
    IDbContextFactory<NetworkTesterDbContext> contexts,
    DiskSpaceGuard gate,
    ILogger<RunStore> logger) : IRunStore
{
    private const double MicrosecondsPerMs = 1_000;
    private const double PpmPerPercent = 10_000;

    public async Task CreateAsync(Run run, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(run);
        await using var context = await contexts.CreateDbContextAsync(ct).ConfigureAwait(false);
        var row = new RunEntity { Id = run.Id.Value };
        Fill(row, run);
        context.Runs.Add(row);
        await context.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    public async Task SaveAsync(Run run, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(run);
        await using var context = await contexts.CreateDbContextAsync(ct).ConfigureAwait(false);
        var row = await context.Runs.FirstOrDefaultAsync(r => r.Id == run.Id.Value, ct).ConfigureAwait(false)
            ?? throw new KeyNotFoundException($"Run {run.Id} was never created.");
        Fill(row, run);
        await context.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Upserts the chunk (the Engine rewrites the current hour's chunk as it grows). A per-packet chunk is skipped
    /// while the disk gate is paused; a full disk pauses the gate and logs a warning instead of throwing.
    /// </summary>
    public async Task AppendChunkAsync(SampleChunk chunk, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(chunk);
        try
        {
            if (SampleRetentionClass.IsPerPacketRaw(chunk.Kind) && !await gate.AllowRawAsync(ct).ConfigureAwait(false))
            {
                return;
            }

            await using var context = await contexts.CreateDbContextAsync(ct).ConfigureAwait(false);
            var row = await context.RunSamples
                .FirstOrDefaultAsync(s => s.RunId == chunk.RunId.Value && s.Kind == chunk.Kind && s.ChunkIndex == chunk.ChunkIndex, ct)
                .ConfigureAwait(false);
            if (row is null)
            {
                row = new RunSampleEntity { RunId = chunk.RunId.Value, Kind = chunk.Kind, ChunkIndex = chunk.ChunkIndex };
                context.RunSamples.Add(row);
            }

            row.StartUtcTicks = chunk.StartUtc.UtcTicks;
            row.EndUtcTicks = chunk.EndUtc.UtcTicks;
            row.Count = chunk.Count;
            row.Payload = chunk.Payload;
            await context.SaveChangesAsync(ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (DiskSpaceGuard.IsDiskFull(ex))
        {
            gate.MarkDiskFull();
            LogDiskFull(logger, chunk.Kind, ex);
        }
    }

    public async Task<Run?> GetAsync(RunId id, CancellationToken ct)
    {
        await using var context = await contexts.CreateDbContextAsync(ct).ConfigureAwait(false);
        var row = await context.Runs.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id.Value, ct).ConfigureAwait(false);
        return row is null ? null : ToRun(row);
    }

    public async IAsyncEnumerable<SampleChunk> ReadChunksAsync(
        RunId id, SampleChunkKind kind, [EnumeratorCancellation] CancellationToken ct)
    {
        var context = await contexts.CreateDbContextAsync(ct).ConfigureAwait(false);
        await using (context.ConfigureAwait(false))
        {
            var rows = context.RunSamples.AsNoTracking()
                .Where(s => s.RunId == id.Value && s.Kind == kind)
                .OrderBy(s => s.ChunkIndex)
                .AsAsyncEnumerable()
                .WithCancellation(ct)
                .ConfigureAwait(false);
            await foreach (var row in rows)
            {
                yield return new SampleChunk(
                    id,
                    row.Kind,
                    row.ChunkIndex,
                    StoredTime.FromTicks(row.StartUtcTicks),
                    StoredTime.FromTicks(row.EndUtcTicks),
                    row.Count,
                    row.Payload);
            }
        }
    }

    public async Task<IReadOnlyList<RunListItem>> ListForPeerAsync(
        DeviceId peerId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct)
    {
        var from = fromUtc.UtcTicks;
        var to = toUtc.UtcTicks;
        await using var context = await contexts.CreateDbContextAsync(ct).ConfigureAwait(false);
        var rows = await context.Runs.AsNoTracking()
            .Where(r => r.PeerId == peerId.Value && r.StartedUtcTicks >= from && r.StartedUtcTicks < to
                && r.Profile != ProfileKind.Monitoring)
            .OrderByDescending(r => r.StartedUtcTicks)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        return [.. rows.Select(row => RunListItem.From(ToRun(row)))];
    }

    /// <summary>Ends every Running run (not the per-pair Monitoring pseudo-runs, G15) at its last chunk or its start.</summary>
    public async Task<int> MarkOrphansFailedAsync(Func<Run, string> reason, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(reason);
        await using var context = await contexts.CreateDbContextAsync(ct).ConfigureAwait(false);
        var rows = await context.Runs
            .Where(r => r.State == RunState.Running && r.Profile != ProfileKind.Monitoring)
            .ToListAsync(ct)
            .ConfigureAwait(false);
        foreach (var row in rows)
        {
            var lastChunkEnd = await context.RunSamples
                .Where(s => s.RunId == row.Id)
                .MaxAsync(s => (long?)s.EndUtcTicks, ct)
                .ConfigureAwait(false);
            var run = ToRun(row);
            Fill(row, run with
            {
                Outcome = RunOutcome.Failed(reason(run)),
                EndedUtc = StoredTime.FromTicks(lastChunkEnd) ?? run.StartedUtc,
            });
        }

        await context.SaveChangesAsync(ct).ConfigureAwait(false);
        return rows.Count;
    }

    public async Task SaveNotesAsync(RunId id, string? label, string? notes, CancellationToken ct)
    {
        await using var context = await contexts.CreateDbContextAsync(ct).ConfigureAwait(false);
        var changed = await context.Runs
            .Where(r => r.Id == id.Value)
            .ExecuteUpdateAsync(set => set.SetProperty(r => r.Label, label).SetProperty(r => r.Notes, notes), ct)
            .ConfigureAwait(false);
        if (changed == 0)
        {
            throw new KeyNotFoundException($"No run {id}.");
        }
    }

    private static void Fill(RunEntity row, Run run)
    {
        row.PeerId = run.PeerId.Value;
        row.Profile = run.Profile;
        row.IsInitiator = run.IsInitiator;
        row.SpecJson = StorageJson.Serialize<IReadOnlyList<TestSpec>>([.. run.Plan.Phases.SelectMany(phase => phase.Specs)]);
        row.GrantedJson = StorageJson.Serialize(run.Granted);
        row.PlanJson = StorageJson.Serialize(run.Plan);
        row.ProtocolVersion = run.ProtocolVersion;
        row.State = run.Outcome.State;
        row.OutcomeJson = StorageJson.Serialize(run.Outcome);
        row.StartedUtcTicks = run.StartedUtc.UtcTicks;
        row.EndedUtcTicks = run.EndedUtc?.UtcTicks;
        row.StartedByUser = run.StartedBy.UserName;
        row.StartedByDevice = run.StartedBy.DeviceName;
        row.SummaryJson = StorageJson.Serialize(run.Summary);
        row.BadgesJson = StorageJson.Serialize(run.Badges);
        row.FindingsJson = StorageJson.Serialize(run.Findings);
        row.ThresholdsJson = run.ThresholdsUsed is null ? null : StorageJson.Serialize(run.ThresholdsUsed);
        row.VerdictJson = run.Verdict is null ? null : StorageJson.Serialize(run.Verdict);
        row.PhasesJson = StorageJson.Serialize(run.Phases);
        row.ClockJson = run.LocalClock is null && run.PeerClock is null && run.TimeSteps.Count == 0
            ? null
            : StorageJson.Serialize(new RunClock(run.LocalClock, run.PeerClock, run.TimeSteps));
        row.Label = run.Label;
        row.Notes = run.Notes;
        FillSummaryColumns(row, run);
    }

    /// <summary>Headline figures from small probes only (M-9), loss in parts per million, trust = worst badge level.</summary>
    private static void FillSummaryColumns(RunEntity row, Run run)
    {
        var latency = run.Summary.Latency;
        row.RttP50Us = ToMicroseconds(latency?.Small.P50Ms);
        row.JitterUs = ToMicroseconds(latency?.Jitter.MeanMs);
        row.LossPpm = latency?.SmallLoss.LossPercent is { } percent ? (long)Math.Round(percent * PpmPerPercent, MidpointRounding.AwayFromZero) : null;
        row.ForwardMbps = run.Summary.Throughput?.Forward?.GoodputMbps;
        row.ReverseMbps = run.Summary.Throughput?.Reverse?.GoodputMbps;
        row.TrustLevel = TrustBadgeEvaluator.TrustText(run.Badges).Level;
    }

    private static long? ToMicroseconds(double? ms) =>
        ms is { } value ? (long)Math.Round(value * MicrosecondsPerMs, MidpointRounding.AwayFromZero) : null;

    private static Run ToRun(RunEntity row)
    {
        var clock = row.ClockJson is null ? null : StorageJson.Deserialize<RunClock>(row.ClockJson);
        return ToRunCore(row) with
        {
            LocalClock = clock?.Local,
            PeerClock = clock?.Peer,
            TimeSteps = clock?.Steps ?? [],
        };
    }

    private static Run ToRunCore(RunEntity row) => new()
    {
        Id = new RunId(row.Id),
        PeerId = new DeviceId(row.PeerId),
        Profile = row.Profile,
        Plan = StorageJson.Deserialize<RunPlan>(row.PlanJson),
        Granted = StorageJson.Deserialize<IReadOnlyList<TestSpec>>(row.GrantedJson),
        ProtocolVersion = row.ProtocolVersion,
        StartedUtc = StoredTime.FromTicks(row.StartedUtcTicks),
        EndedUtc = StoredTime.FromTicks(row.EndedUtcTicks),
        StartedBy = new ReportedUser(row.StartedByUser, row.StartedByDevice),
        Outcome = StorageJson.Deserialize<RunOutcome>(row.OutcomeJson),
        Phases = StorageJson.Deserialize<IReadOnlyList<PhaseProgress>>(row.PhasesJson),
        Summary = StorageJson.Deserialize<RunSummary>(row.SummaryJson),
        Badges = StorageJson.Deserialize<IReadOnlyList<TrustBadge>>(row.BadgesJson),
        Findings = StorageJson.Deserialize<IReadOnlyList<Finding>>(row.FindingsJson),
        ThresholdsUsed = row.ThresholdsJson is null ? null : StorageJson.Deserialize<CallsThresholds>(row.ThresholdsJson),
        Verdict = row.VerdictJson is null ? null : StorageJson.Deserialize<CallsVerdict>(row.VerdictJson),
        Label = row.Label,
        Notes = row.Notes,
        IsInitiator = row.IsInitiator,
    };

    /// <summary>The <c>ClockJson</c> column: the run's clock members (PRP 12).</summary>
    private sealed record RunClock(ClockStatus? Local, ClockStatus? Peer, IReadOnlyList<TimeStep>? Steps);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The disk is full: a {Kind} sample chunk was not stored and raw samples are paused")]
    private static partial void LogDiskFull(ILogger logger, SampleChunkKind kind, Exception exception);
}

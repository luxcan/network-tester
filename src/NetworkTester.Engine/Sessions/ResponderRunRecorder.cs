using Microsoft.Extensions.Logging;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.HostMetrics;
using NetworkTester.Domain.Mtu;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Persistence;
using NetworkTester.Engine.Runners.PathMtu;
using NetworkTester.Engine.Runs;
using NetworkTester.Protocol.Messages;

namespace NetworkTester.Engine.Sessions;

/// <summary>
/// The responder's copy of each run it serves (FEATURES 2.4 "both ends record it"): one Runs row under the initiator's
/// run id (<c>IsInitiator = false</c>), its phases and granted specs as the TestRequests arrive, and the outcome — the
/// initiator's from <c>ResultAck</c>, or this side's own when none comes — with the Test Activity row (and, for a run that served Find MTU, its FindMtu row, PRP 11 G10). Thread-safe.
/// </summary>
internal sealed partial class ResponderRunRecorder(IRunStore runs, IActivityLog activity, TimeProvider time, ILogger<ResponderRunRecorder> logger)
    : IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<RunId, RecordedRun> _open = [];

    /// <summary>Adds one granted test to the run's copy, creating the copy on the run's first test.</summary>
    public async Task AddTestAsync(RunId runId, TestRequestBody request, TestSpec granted, DeviceId peer, string peerName, string localName, int protocolVersion, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_open.TryGetValue(runId, out var recorded))
            {
                recorded.Run = WithTest(recorded.Run, request.Phase, granted);
                await runs.SaveAsync(recorded.Run, ct).ConfigureAwait(false);
                return;
            }

            var run = WithTest(
                new Run
                {
                    Id = runId,
                    PeerId = peer,
                    Profile = request.Profile,
                    Plan = new RunPlan(request.Profile, [], TimeSpan.Zero, TotalIsApproximate: false, IsHeavy: false),
                    Granted = [],
                    ProtocolVersion = protocolVersion,
                    StartedUtc = request.RunStartedUtc,
                    StartedBy = new ReportedUser(request.RequestedBy.UserName, request.RequestedBy.DeviceName),
                    Outcome = RunOutcome.Running,
                    Phases = [],
                    IsInitiator = false,
                },
                request.Phase,
                granted);
            _open[runId] = new RecordedRun(run, peerName, localName);
            await runs.CreateAsync(run, ct).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// PRP 11: one Find MTU direction's result as this device saw it, into its half of the copy's <c>Summary.Mtu</c>, and
    /// the raw tries of a search this device ran (the reverse one) as that direction's <c>Mtu</c> chunk.
    /// </summary>
    public async Task AddMtuAsync(RunId runId, TestDirection direction, MtuSummary part, IReadOnlyList<MtuProbeResult> steps, DateTimeOffset startUtc, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(part);
        ArgumentNullException.ThrowIfNull(steps);
        bool open;
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            open = _open.TryGetValue(runId, out var recorded);
            if (open)
            {
                var summary = recorded!.Run.Summary;
                recorded.Run = recorded.Run with { Summary = summary with { Mtu = MtuSummaryMerge.Combine(summary.Mtu, part, direction) } };
            }
        }
        finally
        {
            _gate.Release();
        }

        if (!open || steps.Count == 0)
        {
            return;
        }

        try
        {
            await runs.AppendChunkAsync(PathMtuRunnerOutput.Chunk(runId, direction, [.. steps], startUtc, time.GetUtcNow()), ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // As SaveOutcomeAsync: Engine cannot name the store's exception types; the summary is kept, the raw tries are not.
            var error = ex.GetType().Name;
            LogMtuChunkFailed(logger, runId, error, ex);
        }
    }

    /// <summary>
    /// PRP 13 (§8 Q2): this device's own host series for the run, as its <c>HostMetricsLocal</c> chunks and the copy's
    /// <c>Summary.Host</c> (the peer side stays null: the responder does not store the initiator's samples).
    /// <paramref name="samples"/> is the run's whole series so far: sampling that stopped (a dead-man) and started again
    /// on a later TestRequest hands it on again, longer, and only then is it stored again — the summary over every second,
    /// the chunks from the hour of the first new second (a chunk is upserted by its index, so none is written twice).
    /// A series no longer than the stored one changes nothing.
    /// </summary>
    public async Task AddHostAsync(RunId runId, IReadOnlyList<HostMetricsSample> samples, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(samples);
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (!_open.TryGetValue(runId, out var recorded) || samples.Count <= recorded.HostSamplesStored)
            {
                return;
            }

            var firstNewUtc = new DateTimeOffset(samples[recorded.HostSamplesStored].UtcTicks, TimeSpan.Zero);
            var host = HostMetricsSummarizer.Summarize(samples, [], recorded.LocalName, recorded.PeerName);
            recorded.Run = recorded.Run with { Summary = recorded.Run.Summary with { Host = host } };
            recorded.HostSamplesStored = samples.Count;
            try
            {
                // Under the gate: two hand-overs of one run never interleave their chunk writes.
                foreach (var chunk in HostMetricsChunks.Build(runId, recorded.Run.StartedUtc, samples, SampleChunkKind.HostMetricsLocal).Where(c => c.EndUtc >= firstNewUtc))
                {
                    await runs.AppendChunkAsync(chunk, ct).ConfigureAwait(false);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // As AddMtuAsync: the summary is kept, the per-second series is not.
                var error = ex.GetType().Name;
                LogHostChunkFailed(logger, runId, error, ex);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();

    public bool IsOpen(RunId runId)
    {
        _gate.Wait();
        try
        {
            return _open.ContainsKey(runId);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Ends the copy with <paramref name="outcome"/> and writes the Test row; a second call for the same run does nothing.</summary>
    public async Task SaveOutcomeAsync(RunId runId, RunOutcome outcome, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        Run run;
        RecordedRun recorded;
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (!_open.Remove(runId, out recorded!))
            {
                return;
            }

            run = recorded.Run with
            {
                Outcome = outcome,
                EndedUtc = time.GetUtcNow(),
                Phases = EndPhases(recorded.Run.Phases, outcome),
            };
        }
        finally
        {
            _gate.Release();
        }

        try
        {
            await runs.SaveAsync(run, ct).ConfigureAwait(false);
            await activity.AppendAsync(RunActivityText.TestRow(run, recorded.PeerName, recorded.LocalName, null, time.GetUtcNow()), ct).ConfigureAwait(false);
            if (RunActivityText.FindMtuRow(run, recorded.PeerName, recorded.LocalName, time.GetUtcNow()) is { } findMtu)
            {
                await activity.AppendAsync(findMtu, ct).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Engine cannot name the store's exception types: the copy stays Running and orphan recovery ends it at next start.
            var error = ex.GetType().Name;
            LogSaveFailed(logger, runId, error, ex);
        }
    }

    public static RunOutcome FromDto(OutcomeDto dto)
    {
        ArgumentNullException.ThrowIfNull(dto);
        return new RunOutcome(dto.State, dto.Reason, dto.StoppedBy, dto.StoppedAtMs is { } ms ? TimeSpan.FromMilliseconds(ms) : null, dto.Partial);
    }

    public static OutcomeDto ToDto(RunOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        return new OutcomeDto(outcome.State, outcome.IsPartial, outcome.Reason, outcome.StoppedBy, outcome.StoppedAtElapsed is { } at ? (long)at.TotalMilliseconds : null);
    }

    private static Run WithTest(Run run, PhaseKind phase, TestSpec granted)
    {
        var phases = run.Plan.Phases.ToList();
        var index = phases.FindIndex(p => p.Kind == phase);
        if (index < 0)
        {
            var name = RunActivityText.PhaseName(phase);
            phases.Add(new PhasePlan(phase, name, name, string.Empty, [granted], Concurrent: false));
        }
        else
        {
            phases[index] = phases[index] with { Specs = [.. phases[index].Specs, granted] };
        }

        var plan = run.Plan with { Phases = phases, IsHeavy = run.Plan.IsHeavy || granted is TcpThroughputSpec };
        var progress = run.Phases.Any(p => p.Kind == phase)
            ? run.Phases
            : [.. run.Phases.Select(p => p.State == PhaseState.Current ? p with { State = PhaseState.Done } : p),
                new PhaseProgress(phase, RunActivityText.PhaseName(phase), PhaseState.Current, string.Empty)];
        return run with { Plan = plan, Granted = [.. run.Granted, granted], Phases = progress };
    }

    private static IReadOnlyList<PhaseProgress> EndPhases(IReadOnlyList<PhaseProgress> phases, RunOutcome outcome)
    {
        var last = outcome.State switch
        {
            RunState.Stopped => PhaseState.Stopped,
            RunState.Failed => PhaseState.Failed,
            _ => PhaseState.Done,
        };
        return [.. phases.Select(p => p.State == PhaseState.Current ? p with { State = last } : p)];
    }

    [LoggerMessage(EventId = 8020, Level = LogLevel.Warning, Message = "Could not save the responder copy of run {RunId}: {Error}")]
    private static partial void LogSaveFailed(ILogger logger, RunId runId, string error, Exception exception);

    [LoggerMessage(EventId = 8021, Level = LogLevel.Warning, Message = "Could not store the Find MTU tries of the responder copy of run {RunId}: {Error}")]
    private static partial void LogMtuChunkFailed(ILogger logger, RunId runId, string error, Exception exception);

    [LoggerMessage(EventId = 8022, Level = LogLevel.Warning, Message = "Could not store the host metrics of the responder copy of run {RunId}: {Error}")]
    private static partial void LogHostChunkFailed(ILogger logger, RunId runId, string error, Exception exception);

    private sealed class RecordedRun(Run run, string peerName, string localName)
    {
        public Run Run { get; set; } = run;

        /// <summary>How many of the run's host seconds are already in <c>Summary.Host</c> and the chunks.</summary>
        public int HostSamplesStored { get; set; }

        public string PeerName { get; } = peerName;

        public string LocalName { get; } = localName;
    }
}

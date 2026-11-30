using NetworkTester.Domain.Profiles;

namespace NetworkTester.Engine.Runs;

/// <summary>Runs a <see cref="RunPlan"/> as one suite under one run id on one control connection, recorded on both ends.</summary>
public interface IRunCoordinator
{
    /// <summary>The peer's state and the granted values with the responder's reasons; arms nothing, loads nothing.</summary>
    Task<RunPreflight> PreflightAsync(RunRequest request, CancellationToken ct);

    /// <summary>
    /// Returns the live session at once (the run goes on in the background). <see cref="InvalidOperationException"/>
    /// with the display reason when the run cannot start here (peer not running or revoked, this device serving a heavy
    /// test, a Latency run already on the pair).
    /// </summary>
    Task<IRunSession> StartAsync(RunRequest request, CancellationToken ct);

    IReadOnlyList<IRunSession> ActiveRuns { get; }

    event EventHandler<RunSessionEventArgs>? RunStarted;

    event EventHandler<RunSessionEventArgs>? RunEnded;
}

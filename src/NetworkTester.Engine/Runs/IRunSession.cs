using NetworkTester.Domain.Runs;

namespace NetworkTester.Engine.Runs;

/// <summary>One live run this device initiated.</summary>
public interface IRunSession
{
    RunId Id { get; }

    /// <summary>Immutable; replaced at most once per second.</summary>
    RunSnapshot Current { get; }

    /// <summary>Raised on an engine thread: view models marshal through <c>IUiDispatcher</c>.</summary>
    event EventHandler<RunUpdatedEventArgs>? Updated;

    /// <summary>Ends the run within 1 s and keeps the partial result ("Stopped by a.lee at 0:14 · partial").</summary>
    Task StopAsync(string stoppedBy, CancellationToken ct);

    /// <summary>The stored run, once it has ended (completed, stopped or failed).</summary>
    Task<Run> Completion { get; }
}

using System.Collections.Concurrent;
using NetworkTester.Domain.Runs;
using NetworkTester.Engine.Runs;

namespace NetworkTester.App.Tests.Support;

/// <summary>
/// A live run a test drives: <see cref="Publish"/> replaces <see cref="Current"/> and raises <see cref="Updated"/> (on a pool
/// thread with <see cref="PublishOnPoolThreadAsync"/>, as the engine does); <see cref="End"/> / <see cref="Fail"/> complete it.
/// </summary>
internal sealed class FakeRunSession(RunSnapshot initial) : IRunSession
{
    private readonly TaskCompletionSource<Run> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private RunSnapshot _current = initial;

    public event EventHandler<RunUpdatedEventArgs>? Updated;

    public RunId Id { get; } = initial.Id;

    public RunSnapshot Current => Volatile.Read(ref _current);

    public Task<Run> Completion => _completion.Task;

    public ConcurrentQueue<string> Stops { get; } = new();

    /// <summary>Completes <see cref="StopAsync"/>; null completes it at once.</summary>
    public TaskCompletionSource? StopGate { get; set; }

    public int SubscriberCount => Updated?.GetInvocationList().Length ?? 0;

    public void Publish(RunSnapshot snapshot)
    {
        Volatile.Write(ref _current, snapshot);
        Updated?.Invoke(this, new RunUpdatedEventArgs(snapshot));
    }

    public Task PublishOnPoolThreadAsync(RunSnapshot snapshot) => Task.Run(() => Publish(snapshot));

    public Task StopAsync(string stoppedBy, CancellationToken ct)
    {
        Stops.Enqueue(stoppedBy);
        return StopGate?.Task ?? Task.CompletedTask;
    }

    public void End(Run run) => _completion.TrySetResult(run);

    public void Fail(Exception failure) => _completion.TrySetException(failure);
}

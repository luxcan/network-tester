using System.Collections.Concurrent;
using NetworkTester.App.Infrastructure;

namespace NetworkTester.App.Tests.Support;

/// <summary>Queues posts until <see cref="RunPending"/>, so a test can prove nothing changed before the UI thread ran (G1).</summary>
internal sealed class QueuedUiDispatcher : IUiDispatcher
{
    private readonly ConcurrentQueue<Action> _pending = new();

    public int PendingCount => _pending.Count;

    public bool CheckAccess() => true;

    public void Post(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        _pending.Enqueue(action);
    }

    public Task InvokeAsync(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        action();
        return Task.CompletedTask;
    }

    public void RunPending()
    {
        while (_pending.TryDequeue(out var action))
        {
            action();
        }
    }
}

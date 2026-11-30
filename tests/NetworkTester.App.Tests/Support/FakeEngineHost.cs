using System.Collections.Concurrent;
using NetworkTester.Engine.Hosting;

namespace NetworkTester.App.Tests.Support;

/// <summary>An <see cref="IEngineHost"/> whose Responder state a test sets and whose stops it records (optionally never completing).</summary>
internal sealed class FakeEngineHost : IEngineHost
{
    private ResponderStatus _responder = ResponderStatus.NotStarted;

    public event EventHandler? ResponderStatusChanged;

    public ConcurrentQueue<EngineStopReason> StopReasons { get; } = new();

    /// <summary>When true, StopAsync never completes and ignores its token (a hung engine).</summary>
    public bool HangOnStop { get; set; }

    public ResponderStatus Responder => Volatile.Read(ref _responder);

    /// <summary>Sets the state and raises the event on a thread-pool thread, as the engine does.</summary>
    public Task SetResponderFromEngineThreadAsync(ResponderStatus status) => Task.Run(() =>
    {
        Volatile.Write(ref _responder, status);
        ResponderStatusChanged?.Invoke(this, EventArgs.Empty);
    });

    public void SetResponder(ResponderStatus status) => Volatile.Write(ref _responder, status);

    public Task StartAsync(CancellationToken ct) => Task.CompletedTask;

    public Task StopAsync(EngineStopReason reason, CancellationToken ct)
    {
        StopReasons.Enqueue(reason);
        return HangOnStop ? new TaskCompletionSource().Task : Task.CompletedTask;
    }

    public Task ApplySettingsAsync(CancellationToken ct) => Task.CompletedTask;
}

using System.Collections.Concurrent;
using NetworkTester.Engine.SelfTest;

namespace NetworkTester.App.Tests.Support;

/// <summary>
/// Records who started a self-test; <see cref="Gate"/> keeps it running, <see cref="Refusal"/> refuses it at once;
/// <see cref="Last"/> and <see cref="RaiseChanged"/> drive Settings (PRP 20).
/// </summary>
internal sealed class FakeSelfTestService : ISelfTestService
{
    public event EventHandler? Changed;

    public SelfTestResult? Last { get; set; }

    public void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);

    public bool IsRunning => Gate is { Task.IsCompleted: false };

    public ConcurrentQueue<string> Started { get; } = new();

    /// <summary>The running self-test's end; null = it finishes at once with no result.</summary>
    public TaskCompletionSource<SelfTestResult?>? Gate { get; set; }

    /// <summary>Refuses the start with this message (an <see cref="InvalidOperationException"/>), as the service does while a run is active.</summary>
    public string? Refusal { get; set; }

    public Task<SelfTestResult?> RunAsync(string startedBy, CancellationToken ct)
    {
        Started.Enqueue(startedBy);
        return Refusal is { } refusal
            ? Task.FromException<SelfTestResult?>(new InvalidOperationException(refusal))
            : Gate?.Task ?? Task.FromResult<SelfTestResult?>(null);
    }

    public Task RunIfDueAsync(CancellationToken ct) => Task.CompletedTask;
}

using System.Collections.Concurrent;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Runs;

namespace NetworkTester.Engine.Tests.Support.Fakes;

/// <summary>
/// A scripted <see cref="ITestResponder"/> of any kind (PRP 22 Stage B): answers at once with a small report, or (with
/// <see cref="UntilCancelled"/>) serves until Stop, the dead-man or the connection ends it and then reports what it
/// has. Records every served session so tests can see what was armed and when it ended.
/// </summary>
internal sealed class FakeTestResponder(TestKind kind) : ITestResponder
{
    private readonly TaskCompletionSource _served = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _ended = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public TestKind Kind => kind;

    public bool UntilCancelled { get; init; }

    /// <summary>Real time before an answer when not <see cref="UntilCancelled"/>.</summary>
    public TimeSpan ServeFor { get; init; } = TimeSpan.Zero;

    public ConcurrentQueue<IResponderSession> Sessions { get; } = new();

    /// <summary>"start" and "end" of every serve, in order: shows whether two sessions overlapped.</summary>
    public ConcurrentQueue<string> Events { get; } = new();

    /// <summary>Completes when the first session starts serving (after <c>Start</c>).</summary>
    public Task Served => _served.Task;

    /// <summary>Completes when the first session's serve returns.</summary>
    public Task Ended => _ended.Task;

    public bool WasCancelled { get; private set; }

    public async Task<ResponderReport> ServeAsync(TestSpec granted, IResponderSession session, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(session);
        Sessions.Enqueue(session);
        Events.Enqueue("start");
        _served.TrySetResult();
        try
        {
            await Task.Delay(UntilCancelled ? Timeout.InfiniteTimeSpan : ServeFor, ct);
        }
        catch (OperationCanceledException)
        {
            WasCancelled = true;
        }
        finally
        {
            Events.Enqueue("end");
            _ended.TrySetResult();
        }

        return new ResponderReport(kind, 3, [0b0000_0111], [1_000, 2_000, 3_000], session.Armed.HighestSeq, null, null, [], null, [], null);
    }
}

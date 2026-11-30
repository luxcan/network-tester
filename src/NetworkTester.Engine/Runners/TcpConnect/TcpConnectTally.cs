namespace NetworkTester.Engine.Runners.TcpConnect;

/// <summary>
/// The connect-time attempts one armed session made at <see cref="TcpDataPort"/>. Kept by the data port per session and
/// created by whichever comes first — the first attempt or <see cref="TcpConnectResponder.ServeAsync"/> — because the
/// initiator starts connecting as soon as it has sent <c>Start</c>. Thread-safe.
/// </summary>
internal sealed class TcpConnectTally : ITcpConnectSink
{
    private readonly Lock _lock = new();
    private TaskCompletionSource? _done;
    private int _target;
    private int _accepted;
    private int _closed;

    public int Accepted
    {
        get
        {
            lock (_lock)
            {
                return _accepted;
            }
        }
    }

    public int Closed
    {
        get
        {
            lock (_lock)
            {
                return _closed;
            }
        }
    }

    public void OnAttemptAccepted()
    {
        lock (_lock)
        {
            _accepted++;
        }
    }

    public void OnAttemptClosedByPeer()
    {
        TaskCompletionSource? done;
        lock (_lock)
        {
            _closed++;
            done = _done is not null && _closed >= _target ? _done : null;
        }

        done?.TrySetResult();
    }

    /// <summary>Completes once <paramref name="attempts"/> attempts have been closed by the initiator.</summary>
    public Task WhenClosedAsync(int attempts)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(attempts);
        lock (_lock)
        {
            _target = attempts;
            _done ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            if (_closed >= attempts)
            {
                _done.TrySetResult();
            }

            return _done.Task;
        }
    }
}

using NetworkTester.Domain;
using NetworkTester.Domain.Runs;

namespace NetworkTester.Engine.Sessions;

/// <summary>
/// The device's ONE heavy lease (P-9.2), shared by the responder and the initiator: expiry = granted duration + 10 s;
/// the same run may take it again (a run's next heavy phase), another run may not until it is released or expired.
/// </summary>
public sealed class HeavyLease(TimeProvider time)
{
    private readonly Lock _lock = new();
    private RunId? _run;
    private BusyInfo? _holder;

    /// <summary>Raised (outside the lock) each time a run takes the lease; tests record the acquisition order.</summary>
    internal event EventHandler<RunId>? Acquired;

    /// <summary>Raised (outside the lock) after the lease is taken or released: peer links re-send <c>PeerStatus.busy</c>.</summary>
    internal event EventHandler? Changed;

    /// <summary>Null when free or expired.</summary>
    public BusyInfo? Holder
    {
        get
        {
            lock (_lock)
            {
                return Current();
            }
        }
    }

    /// <summary>The run holding the lease, if it is held.</summary>
    internal RunId? HeldBy
    {
        get
        {
            lock (_lock)
            {
                return Current() is null ? null : _run;
            }
        }
    }

    public bool TryAcquire(RunId run, BusyInfo holder, TimeSpan grantedDuration)
    {
        ArgumentNullException.ThrowIfNull(holder);
        ArgumentOutOfRangeException.ThrowIfLessThan(grantedDuration, TimeSpan.Zero);
        lock (_lock)
        {
            if (Current() is not null && _run != run)
            {
                return false;
            }

            _run = run;
            _holder = holder with { UntilUtc = time.GetUtcNow() + grantedDuration + NetworkTesterDefaults.HeavyLeaseExtra };
        }

        Acquired?.Invoke(this, run);
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>Only the run that holds it can release it.</summary>
    public void Release(RunId run)
    {
        lock (_lock)
        {
            if (_run != run)
            {
                return;
            }

            _run = null;
            _holder = null;
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    private BusyInfo? Current()
    {
        if (_holder is { } holder && holder.UntilUtc <= time.GetUtcNow())
        {
            _holder = null;
            _run = null;
        }

        return _holder;
    }
}

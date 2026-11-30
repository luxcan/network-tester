namespace NetworkTester.App.Infrastructure;

/// <summary>
/// One copy per PC, from any folder (FEATURES 2.8; two copies would fight for the ports): a machine-wide named mutex, and
/// a named event the second launch sets so the first brings its window forward (ui-conventions U-2 step 1). Kernel
/// objects are not files and vanish with the process.
/// </summary>
public sealed class SingleInstanceGuard : IDisposable
{
    public const string DefaultPrefix = @"Global\NetworkTester";

    private readonly Mutex? _mutex;
    private readonly EventWaitHandle? _activate;
    private readonly string _activateName;
    private readonly int _ownerThreadId = Environment.CurrentManagedThreadId;
    private RegisteredWaitHandle? _wait;
    private bool _disposed;

    internal SingleInstanceGuard(string namePrefix)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(namePrefix);
        _activateName = namePrefix + ".Activate";
        try
        {
            _mutex = new Mutex(initiallyOwned: true, namePrefix + ".SingleInstance", out var createdNew);
            if (!createdNew)
            {
                _mutex.Dispose();
                _mutex = null;
                State = SingleInstanceState.RunningHere;
                return;
            }
        }
        catch (UnauthorizedAccessException)
        {
            // G5: the mutex exists but belongs to another Windows user's session.
            _mutex = null;
            State = SingleInstanceState.RunningForAnotherUser;
            return;
        }

        _activate = new EventWaitHandle(false, EventResetMode.AutoReset, _activateName);
        State = SingleInstanceState.Acquired;
    }

    internal SingleInstanceState State { get; }

    public static SingleInstanceGuard Create() => new(DefaultPrefix);

    /// <summary>Second instance: allow the first to take the foreground (G6), then wake it.</summary>
    public void SignalFirstInstance()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (State != SingleInstanceState.RunningHere)
        {
            throw new InvalidOperationException("Only a second instance signals the first.");
        }

        NativeMethods.AllowSetForegroundWindow(NativeMethods.AllowAnyProcess);
        if (EventWaitHandle.TryOpenExisting(_activateName, out var activate))
        {
            using (activate)
            {
                activate.Set();
            }
        }
    }

    /// <summary>First instance: <paramref name="onActivate"/> runs on a thread-pool thread each time a second launch signals.</summary>
    public void ListenForActivation(Action onActivate)
    {
        ArgumentNullException.ThrowIfNull(onActivate);
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_activate is null)
        {
            throw new InvalidOperationException("Only the first instance listens for activation.");
        }

        _wait?.Unregister(null);
        _wait = ThreadPool.RegisterWaitForSingleObject(_activate, (_, _) => onActivate(), null, Timeout.Infinite, executeOnlyOnce: false);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _wait?.Unregister(null);
        _activate?.Dispose();
        if (_mutex is not null)
        {
            // A mutex can only be released by the thread that owns it; from any other thread closing the handle is enough,
            // because the named object goes when its last handle closes (and with the process in any case).
            if (Environment.CurrentManagedThreadId == _ownerThreadId)
            {
                _mutex.ReleaseMutex();
            }

            _mutex.Dispose();
        }
    }
}

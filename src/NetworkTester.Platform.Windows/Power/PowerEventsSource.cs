using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using NetworkTester.Engine.Platform;
using NetworkTester.Platform.Windows.Interop;

namespace NetworkTester.Platform.Windows.Power;

/// <summary>
/// Suspend and resume from <c>PowerRegisterSuspendResumeNotification</c> (a static unmanaged callback whose context is a
/// GC handle to this object, so nothing can be collected under Windows); Locked / Unlocked from a 1 s poll of
/// <see cref="SessionLockState.IsLocked"/>, the one lock source PRP 13 reads too (no window, no message loop and no
/// <c>SystemEvents</c> package, PRP 14 Deviations). Shutdown is the app's own close path and is never raised here.
/// A refused registration is logged once and the stall detector of the monitor still labels the gap (PRP 14 G2).
/// </summary>
internal sealed partial class PowerEventsSource : IPowerEventsSource, IDisposable
{
    private static readonly TimeSpan s_lockPollEvery = TimeSpan.FromSeconds(1);

    private readonly TimeProvider _time;
    private readonly ILogger<PowerEventsSource> _logger;
    private readonly Func<bool> _isLocked;
    private readonly ITimer _lockPoll;
    private GCHandle _self;
    private nint _registration;
    private int _locked;
    private int _disposed;

    public PowerEventsSource(TimeProvider time, ILogger<PowerEventsSource> logger)
        : this(time, logger, SessionLockState.IsLocked)
    {
    }

    internal PowerEventsSource(TimeProvider time, ILogger<PowerEventsSource> logger, Func<bool> isLocked)
    {
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(isLocked);
        _time = time;
        _logger = logger;
        _isLocked = isLocked;
        _locked = isLocked() ? 1 : 0;
        Register();
        _lockPoll = time.CreateTimer(_ => PollLock(), null, s_lockPollEvery, s_lockPollEvery);
    }

    public event EventHandler<PowerEventArgs>? PowerEvent;

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _lockPoll.Dispose();
        if (_registration != 0)
        {
            var error = PowrProf.PowerUnregisterSuspendResumeNotification(_registration);
            _registration = 0;
            if (error != PowrProf.ErrorSuccess)
            {
                LogNotUnregistered(_logger, error);
            }
        }

        if (_self.IsAllocated)
        {
            _self.Free();
        }
    }

    /// <summary>The lock poll, also called by tests: a change of the lock state raises Locked or Unlocked once.</summary>
    internal void PollLock()
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return;
        }

        var locked = _isLocked() ? 1 : 0;
        if (Interlocked.Exchange(ref _locked, locked) != locked)
        {
            Raise(locked == 1 ? PowerEventKind.Locked : PowerEventKind.Unlocked);
        }
    }

    [UnmanagedCallersOnly]
    private static uint OnPowerBroadcast(nint context, uint type, nint setting)
    {
        if (GCHandle.FromIntPtr(context).Target is PowerEventsSource source)
        {
            source.OnBroadcast(type);
        }

        return PowrProf.ErrorSuccess;
    }

    private unsafe void Register()
    {
        _self = GCHandle.Alloc(this);
        var parameters = new PowrProf.DeviceNotifySubscribeParameters
        {
            Callback = &OnPowerBroadcast,
            Context = GCHandle.ToIntPtr(_self),
        };
        var error = PowrProf.PowerRegisterSuspendResumeNotification(PowrProf.DeviceNotifyCallback, parameters, out _registration);
        if (error != PowrProf.ErrorSuccess)
        {
            _registration = 0;
            LogNotRegistered(_logger, error);
        }
    }

    private void OnBroadcast(uint type)
    {
        switch (type)
        {
            case PowrProf.PbtApmSuspend:
                Raise(PowerEventKind.Suspend);
                break;
            case PowrProf.PbtApmResumeAutomatic:
            case PowrProf.PbtApmResumeSuspend:
                Raise(PowerEventKind.Resume);
                break;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Raise(PowerEventKind kind)
    {
        try
        {
            PowerEvent?.Invoke(this, new PowerEventArgs(kind, _time.GetUtcNow()));
        }
        catch (Exception ex)
        {
            // A subscriber's fault must never cross back into Windows' power callback.
            var error = ex.GetType().Name;
            LogSubscriberFailed(_logger, kind, error, ex);
        }
    }

    [LoggerMessage(EventId = 14001, Level = LogLevel.Warning, Message = "Windows refused the suspend / resume notification (error {Error}); sleep is detected from the clock instead")]
    private static partial void LogNotRegistered(ILogger logger, uint error);

    [LoggerMessage(EventId = 14004, Level = LogLevel.Debug, Message = "Windows refused to drop the suspend / resume notification (error {Error})")]
    private static partial void LogNotUnregistered(ILogger logger, uint error);

    [LoggerMessage(EventId = 14002, Level = LogLevel.Warning, Message = "A {Kind} power event handler failed: {Error}")]
    private static partial void LogSubscriberFailed(ILogger logger, PowerEventKind kind, string error, Exception exception);
}

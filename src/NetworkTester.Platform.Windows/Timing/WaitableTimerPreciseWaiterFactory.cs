using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using NetworkTester.Engine.Platform;
using NetworkTester.Engine.Timing;
using NetworkTester.Platform.Windows.Interop;

namespace NetworkTester.Platform.Windows.Timing;

/// <summary>
/// High-resolution waitable timers (Windows 10 1803+). On an older build <c>CreateWaitableTimerExW</c> refuses the flag
/// (PRP 09 G10), so the factory falls back to a normal timer with a spin of at least 2 ms, reports
/// <see cref="HighResolution"/> false (no <c>hires-timer</c> in Hello) and logs that once.
/// </summary>
internal sealed partial class WaitableTimerPreciseWaiterFactory : IPreciseWaiterFactory
{
    private const long FallbackSpinNs = 2_000_000;

    private readonly IMonotonicClock _clock;
    private readonly ILogger<WaitableTimerPreciseWaiterFactory> _logger;
    private readonly Lazy<bool> _highResolution = new(ProbeHighResolution);
    private int _fallbackLogged;

    public WaitableTimerPreciseWaiterFactory(IMonotonicClock clock, ILogger<WaitableTimerPreciseWaiterFactory> logger)
    {
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(logger);
        _clock = clock;
        _logger = logger;
    }

    public bool HighResolution => _highResolution.Value;

    public IPreciseWaiter Create(long spinWindowNs)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(spinWindowNs);
        if (HighResolution)
        {
            var timer = TimingNativeMethods.CreateWaitableTimerEx(0, null, TimingNativeMethods.CreateWaitableTimerHighResolution, TimingNativeMethods.TimerAllAccess);
            if (timer != 0)
            {
                return new WaitableTimerPreciseWaiter(_clock, timer, spinWindowNs);
            }
        }

        var fallback = TimingNativeMethods.CreateWaitableTimerEx(0, null, 0, TimingNativeMethods.TimerAllAccess);
        if (fallback == 0)
        {
            throw new InvalidOperationException("No waitable timer could be created (Win32 error " + Marshal.GetLastPInvokeError() + ").");
        }

        if (Interlocked.Exchange(ref _fallbackLogged, 1) == 0)
        {
            LogFallback(_logger);
        }

        return new WaitableTimerPreciseWaiter(_clock, fallback, Math.Max(spinWindowNs, FallbackSpinNs));
    }

    private static bool ProbeHighResolution()
    {
        var timer = TimingNativeMethods.CreateWaitableTimerEx(0, null, TimingNativeMethods.CreateWaitableTimerHighResolution, TimingNativeMethods.TimerAllAccess);
        if (timer == 0)
        {
            return false;
        }

        TimingNativeMethods.CloseHandle(timer);
        return true;
    }

    [LoggerMessage(EventId = 9001, Level = LogLevel.Warning, Message = "High-resolution waitable timers are not available on this Windows build; pacing uses a normal timer and a 2 ms spin")]
    private static partial void LogFallback(ILogger logger);
}

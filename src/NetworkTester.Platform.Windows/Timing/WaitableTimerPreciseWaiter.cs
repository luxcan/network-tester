using System.Runtime.InteropServices;
using NetworkTester.Engine.Platform;
using NetworkTester.Engine.Timing;
using NetworkTester.Platform.Windows.Interop;

namespace NetworkTester.Platform.Windows.Timing;

/// <summary>
/// A waitable timer to <c>target − spin</c>, then a spin on the monotonic clock (FEATURES 2.3.0). Each timer wait is at
/// most 50 ms, so a cancellation is noticed within that. One per dedicated thread; owns its timer handle.
/// </summary>
internal sealed class WaitableTimerPreciseWaiter : IPreciseWaiter
{
    private const long MaxSleepNs = 50_000_000;
    private const long NanosecondsPer100Ns = 100;
    private const int SpinIterations = 20;

    private readonly IMonotonicClock _clock;
    private readonly long _spinWindowNs;
    private nint _timer;

    public WaitableTimerPreciseWaiter(IMonotonicClock clock, nint timer, long spinWindowNs)
    {
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentOutOfRangeException.ThrowIfNegative(spinWindowNs);
        _clock = clock;
        _timer = timer;
        _spinWindowNs = spinWindowNs;
    }

    public void WaitUntil(long targetNs, CancellationToken ct)
    {
        ObjectDisposedException.ThrowIf(_timer == 0, this);
        while (true)
        {
            var remaining = targetNs - _clock.NowNs();
            if (remaining <= 0 || ct.IsCancellationRequested)
            {
                return;
            }

            if (remaining > _spinWindowNs)
            {
                var sleepNs = Math.Min(remaining - _spinWindowNs, MaxSleepNs);
                var due = -Math.Max(1, sleepNs / NanosecondsPer100Ns);   // negative = relative, in 100 ns units
                if (!TimingNativeMethods.SetWaitableTimerEx(_timer, due, 0, 0, 0, 0, 0)
                    || TimingNativeMethods.WaitForSingleObject(_timer, TimingNativeMethods.Infinite) == TimingNativeMethods.WaitFailed)
                {
                    throw new InvalidOperationException("The waitable timer failed (Win32 error " + Marshal.GetLastPInvokeError() + ").");
                }

                continue;
            }

            // Spin phase: no Sleep, no Yield.
            while (_clock.NowNs() < targetNs)
            {
                Thread.SpinWait(SpinIterations);
            }

            return;
        }
    }

    public void Dispose()
    {
        var timer = Interlocked.Exchange(ref _timer, 0);
        if (timer != 0)
        {
            TimingNativeMethods.CloseHandle(timer);
        }
    }
}

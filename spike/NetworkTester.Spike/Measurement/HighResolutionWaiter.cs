using System.ComponentModel;
using NetworkTester.Spike.Interop;

namespace NetworkTester.Spike.Measurement;

/// <summary>
/// FEATURES 2.3.0 pacing: a high-resolution waitable timer (<c>CREATE_WAITABLE_TIMER_HIGH_RESOLUTION</c>, Windows 10
/// 1803+) for the bulk of the wait, then a spin on the monotonic clock for the last min(1 ms, 20 % of the interval).
/// One instance per thread.
/// </summary>
internal sealed class HighResolutionWaiter : IDisposable
{
    private readonly nint _timer;

    public HighResolutionWaiter()
    {
        _timer = NativeMethods.CreateWaitableTimerEx(0, null, NativeMethods.CreateWaitableTimerHighResolution, NativeMethods.TimerAllAccess);
        if (_timer == 0)
        {
            throw new Win32Exception();
        }
    }

    /// <summary>How late the timer itself woke on the last wait (ns after the requested wake), or -1 when it was not armed.</summary>
    public long LastTimerLateNs { get; private set; } = -1;

    /// <summary>Waits until <paramref name="dueNs"/> on <see cref="MonotonicNs"/>; the last <paramref name="spinNs"/> spin.</summary>
    public void WaitUntil(long dueNs, long spinNs)
    {
        var wakeAt = dueNs - spinNs;
        var remain = wakeAt - MonotonicNs.Now();
        LastTimerLateNs = -1;
        if (remain > 0)
        {
            var due = -(remain / 100);
            if (due < 0)
            {
                if (!NativeMethods.SetWaitableTimerEx(_timer, in due, 0, 0, 0, 0, 0))
                {
                    throw new Win32Exception();
                }

                if (NativeMethods.WaitForSingleObject(_timer, NativeMethods.Infinite) != NativeMethods.WaitObject0)
                {
                    throw new Win32Exception();
                }

                LastTimerLateNs = MonotonicNs.Now() - wakeAt;
            }
        }

        while (MonotonicNs.Now() < dueNs)
        {
            Thread.SpinWait(20);
        }
    }

    public void Dispose()
    {
        NativeMethods.CloseHandle(_timer);
    }
}

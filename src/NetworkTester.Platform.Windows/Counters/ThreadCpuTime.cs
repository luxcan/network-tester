using NetworkTester.Engine.Platform;
using NetworkTester.Platform.Windows.Interop;

namespace NetworkTester.Platform.Windows.Counters;

/// <summary>The calling thread's kernel + user time from <c>GetThreadTimes(GetCurrentThread())</c> (PRP 13 G5). Allocation-free.</summary>
internal sealed class ThreadCpuTime : IThreadCpuTime
{
    private const long NanosecondsPerFileTimeTick = 100;

    public long CurrentThreadCpuNs()
    {
        // GetCurrentThread is a pseudo-handle: nothing to close. A failure (never seen) reads as no CPU this time.
        return HostMetricsNativeMethods.GetThreadTimes(TimingNativeMethods.GetCurrentThread(), out _, out _, out var kernel, out var user)
            ? (kernel + user) * NanosecondsPerFileTimeTick
            : 0;
    }
}

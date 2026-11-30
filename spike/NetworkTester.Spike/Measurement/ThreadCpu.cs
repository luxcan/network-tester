using NetworkTester.Spike.Interop;

namespace NetworkTester.Spike.Measurement;

/// <summary>CPU time of the calling thread (kernel + user), in nanoseconds.</summary>
internal static class ThreadCpu
{
    public static long CurrentNs()
    {
        if (!NativeMethods.GetThreadTimes(NativeMethods.GetCurrentThread(), out _, out _, out var kernel, out var user))
        {
            throw new System.ComponentModel.Win32Exception();
        }

        return (kernel + user) * 100;
    }
}

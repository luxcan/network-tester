using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using NetworkTester.Engine.Platform;
using NetworkTester.Platform.Windows.Interop;

namespace NetworkTester.Platform.Windows.Timing;

/// <summary>
/// Opts the process and each measurement thread out of EcoQoS / power throttling (PRP 09 G12): control mask
/// EXECUTION_SPEED | IGNORE_TIMER_RESOLUTION with state 0. Windows 10 refuses the second bit, so the process call retries
/// without it. Never <c>timeBeginPeriod</c>. A refusal is logged once and measuring goes on (the badges show the cost).
/// </summary>
internal sealed partial class ProcessTimingPolicy(ILogger<ProcessTimingPolicy> logger) : IProcessTimingPolicy
{
    private static readonly uint s_stateSize = (uint)Marshal.SizeOf<TimingNativeMethods.PowerThrottlingState>();

    private int _processLogged;
    private int _threadLogged;

    public void OptOutOfPowerThrottling()
    {
        var process = TimingNativeMethods.GetCurrentProcess();
        if (Set(process, TimingNativeMethods.PowerThrottlingExecutionSpeed | TimingNativeMethods.PowerThrottlingIgnoreTimerResolution)
            || Set(process, TimingNativeMethods.PowerThrottlingExecutionSpeed))
        {
            return;
        }

        if (Interlocked.Exchange(ref _processLogged, 1) == 0)
        {
            LogProcessRefused(logger, Marshal.GetLastPInvokeError());
        }
    }

    public void OptOutCurrentThread()
    {
        var state = new TimingNativeMethods.PowerThrottlingState
        {
            Version = TimingNativeMethods.PowerThrottlingCurrentVersion,
            ControlMask = TimingNativeMethods.PowerThrottlingExecutionSpeed,
            StateMask = 0,
        };
        if (!TimingNativeMethods.SetThreadInformation(TimingNativeMethods.GetCurrentThread(), TimingNativeMethods.ThreadPowerThrottling, state, s_stateSize)
            && Interlocked.Exchange(ref _threadLogged, 1) == 0)
        {
            LogThreadRefused(logger, Marshal.GetLastPInvokeError());
        }
    }

    private static bool Set(nint process, uint controlMask)
    {
        var state = new TimingNativeMethods.PowerThrottlingState
        {
            Version = TimingNativeMethods.PowerThrottlingCurrentVersion,
            ControlMask = controlMask,
            StateMask = 0,
        };
        return TimingNativeMethods.SetProcessInformation(process, TimingNativeMethods.ProcessPowerThrottling, state, s_stateSize);
    }

    [LoggerMessage(EventId = 9002, Level = LogLevel.Warning, Message = "Windows refused the power-throttling opt-out for the process (error {Error}); pacing may drift while minimised")]
    private static partial void LogProcessRefused(ILogger logger, int error);

    [LoggerMessage(EventId = 9003, Level = LogLevel.Warning, Message = "Windows refused the power-throttling opt-out for a measurement thread (error {Error})")]
    private static partial void LogThreadRefused(ILogger logger, int error);
}

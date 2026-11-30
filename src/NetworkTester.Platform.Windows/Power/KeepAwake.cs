using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using NetworkTester.Engine.Platform;
using NetworkTester.Platform.Windows.Interop;

namespace NetworkTester.Platform.Windows.Power;

/// <summary>
/// Keep-awake through a power request (PRP 09 G9, §8 Q4). It is handle-based, so unlike <c>SetThreadExecutionState</c>
/// it is not tied to the thread that took it and survives an <c>await</c>. While held, <c>powercfg /requests</c> lists
/// it under SYSTEM. A refused request is logged and measuring goes on.
/// </summary>
internal sealed partial class KeepAwake(ILogger<KeepAwake> logger) : IKeepAwake
{
    private static readonly nint s_invalidHandle = -1;

    public IDisposable Acquire(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        var text = Marshal.StringToHGlobalUni(reason);
        var context = new TimingNativeMethods.ReasonContext
        {
            Version = TimingNativeMethods.PowerRequestContextVersion,
            Flags = TimingNativeMethods.PowerRequestContextSimpleString,
            SimpleReasonString = text,
        };
        var request = TimingNativeMethods.PowerCreateRequest(context);
        if (request == s_invalidHandle || request == 0)
        {
            LogRefused(logger, Marshal.GetLastPInvokeError());
            Marshal.FreeHGlobal(text);
            return new Request(0, 0);
        }

        if (!TimingNativeMethods.PowerSetRequest(request, TimingNativeMethods.PowerRequestSystemRequired))
        {
            LogRefused(logger, Marshal.GetLastPInvokeError());
            TimingNativeMethods.CloseHandle(request);
            Marshal.FreeHGlobal(text);
            return new Request(0, 0);
        }

        return new Request(request, text);
    }

    [LoggerMessage(EventId = 9004, Level = LogLevel.Warning, Message = "Windows refused the keep-awake power request (error {Error}); the PC may sleep during a run")]
    private static partial void LogRefused(ILogger logger, int error);

    /// <summary>Cleared and closed once; the reason string is freed with it.</summary>
    private sealed class Request(nint handle, nint reason) : IDisposable
    {
        private nint _handle = handle;
        private nint _reason = reason;

        public void Dispose()
        {
            var handle = Interlocked.Exchange(ref _handle, 0);
            if (handle != 0)
            {
                TimingNativeMethods.PowerClearRequest(handle, TimingNativeMethods.PowerRequestSystemRequired);
                TimingNativeMethods.CloseHandle(handle);
            }

            var reason = Interlocked.Exchange(ref _reason, 0);
            if (reason != 0)
            {
                Marshal.FreeHGlobal(reason);
            }
        }
    }
}

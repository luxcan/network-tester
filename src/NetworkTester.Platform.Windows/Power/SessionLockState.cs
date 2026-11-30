using System.Runtime.InteropServices;
using NetworkTester.Platform.Windows.Interop;

namespace NetworkTester.Platform.Windows.Power;

/// <summary>
/// Whether this session is locked: <c>WTSQuerySessionInformationW(WTSSessionInfoEx)</c> → <c>SessionFlags ==
/// WTS_SESSIONSTATE_LOCK</c>. No window, no package. The ONE source of the fact (contracts § 5.1): PRP 13's host
/// metrics poll it, PRP 14's power events confirm every session switch with it.
/// </summary>
internal static class SessionLockState
{
    /// <summary>False when Windows does not say (the query failed or the state is unknown).</summary>
    public static bool IsLocked() =>
        TryRead(out var info) && info.SessionFlags == HostMetricsNativeMethods.WtsSessionStateLock;

    /// <summary>This session's WTSINFOEX_LEVEL1_W; false when the query fails or answers another level.</summary>
    internal static bool TryRead(out HostMetricsNativeMethods.WtsInfoExLevel1W info)
    {
        info = default;
        if (!HostMetricsNativeMethods.WtsQuerySessionInformation(
                0, HostMetricsNativeMethods.WtsCurrentSession, HostMetricsNativeMethods.WtsSessionInfoEx, out var buffer, out var bytes))
        {
            return false;
        }

        try
        {
            if (bytes < Marshal.SizeOf<HostMetricsNativeMethods.WtsInfoEx>())
            {
                return false;
            }

            var read = Marshal.PtrToStructure<HostMetricsNativeMethods.WtsInfoEx>(buffer);
            if (read.Level != HostMetricsNativeMethods.WtsInfoExLevel1)
            {
                return false;
            }

            info = read.Data;
            return true;
        }
        finally
        {
            HostMetricsNativeMethods.WtsFreeMemory(buffer);
        }
    }
}

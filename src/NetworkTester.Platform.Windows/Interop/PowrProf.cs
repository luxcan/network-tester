using System.Runtime.InteropServices;

namespace NetworkTester.Platform.Windows.Interop;

/// <summary>
/// powrprof.dll suspend / resume notifications (PRP 14 § 4): a callback, no window handle, delivered on Modern Standby
/// too. <c>DEVICE_NOTIFY_CALLBACK</c> = 2; the power broadcast types are <c>PBT_APMSUSPEND</c> (4),
/// <c>PBT_APMRESUMESUSPEND</c> (7) and <c>PBT_APMRESUMEAUTOMATIC</c> (0x12).
/// </summary>
internal static unsafe partial class PowrProf
{
    public const uint DeviceNotifyCallback = 2;
    public const uint PbtApmSuspend = 4;
    public const uint PbtApmResumeSuspend = 7;
    public const uint PbtApmResumeAutomatic = 0x12;
    public const uint ErrorSuccess = 0;

    [LibraryImport("powrprof.dll")]
    public static partial uint PowerRegisterSuspendResumeNotification(uint flags, in DeviceNotifySubscribeParameters recipient, out nint registrationHandle);

    [LibraryImport("powrprof.dll")]
    public static partial uint PowerUnregisterSuspendResumeNotification(nint registrationHandle);

    /// <summary>DEVICE_NOTIFY_SUBSCRIBE_PARAMETERS: the callback and its context.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct DeviceNotifySubscribeParameters
    {
        public delegate* unmanaged<nint, uint, nint, uint> Callback;

        public nint Context;
    }
}

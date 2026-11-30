using System.Runtime.InteropServices;

namespace NetworkTester.Platform.Windows.Interop;

/// <summary>w32time.dll: the NTP client's status without admin and without localised text (Spike § 6, PRP 12 G1).</summary>
internal static partial class TimeNativeMethods
{
    /// <summary>HRESULT_FROM_WIN32(ERROR_SERVICE_NOT_ACTIVE): w32time is a trigger-start service and often stopped (G2).</summary>
    public const uint ServiceNotActive = 0x80070426;

    [LibraryImport("w32time.dll", StringMarshalling = StringMarshalling.Utf16)]
    public static partial uint W32TimeQueryNTPProviderStatus(string? server, uint flags, string provider, out nint providerData);

    [LibraryImport("w32time.dll")]
    public static partial void W32TimeBufferFree(nint buffer);
}

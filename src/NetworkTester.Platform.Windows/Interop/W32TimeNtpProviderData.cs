using System.Runtime.InteropServices;

namespace NetworkTester.Platform.Windows.Interop;

/// <summary><c>W32TIME_NTP_PROVIDER_DATA</c> (w32time.h; layout from the Win32 docs, 24 B on x64, proven by the Spike).</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct W32TimeNtpProviderData
{
    public uint Size;
    public uint Error;
    public uint ErrorMsgId;
    public uint PeerInfoCount;
    public nint PeerInfo;
}

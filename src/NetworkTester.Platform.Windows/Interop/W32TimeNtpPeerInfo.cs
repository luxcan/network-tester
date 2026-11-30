using System.Runtime.InteropServices;

namespace NetworkTester.Platform.Windows.Interop;

/// <summary>
/// <c>W32TIME_NTP_PEER_INFO</c> (w32time.h; 56 B on x64, proven by the Spike). <see cref="Size"/> is checked against
/// the managed size before any other field is trusted.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct W32TimeNtpPeerInfo
{
    public uint Size;
    public uint ResolveAttempts;
    public ulong TimeRemaining;
    public ulong LastSuccessfulSync;
    public uint LastSyncError;
    public uint LastSyncErrorMsgId;
    public uint ValidDataCounter;
    public uint AuthTypeMsgId;
    public nint UniqueName;
    public byte Mode;
    public byte Stratum;
    public byte Reachability;
    public byte PeerPollInterval;
    public byte HostPollInterval;
}

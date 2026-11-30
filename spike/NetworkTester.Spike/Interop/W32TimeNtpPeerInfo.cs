using System.Runtime.InteropServices;

namespace NetworkTester.Spike.Interop;

/// <summary>
/// <c>W32TIME_NTP_PEER_INFO</c> (w32time.h; not shipped in SDK 10.0.19041.0, layout from the Win32 docs).
/// <see cref="Size"/> is checked against the size the service reports before any field is trusted.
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

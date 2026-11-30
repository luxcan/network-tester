using System.Runtime.InteropServices;

namespace NetworkTester.Spike.Interop;

/// <summary>
/// <c>TCP_INFO_v1</c> (mstcpip.h, SDK 10.0.19041.0, NTDDI_WIN10_RS5). The first 19 fields are <c>TCP_INFO_v0</c>.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct TcpInfoV1
{
    public int State;
    public uint Mss;
    public ulong ConnectionTimeMs;
    public byte TimestampsEnabled;
    public uint RttUs;
    public uint MinRttUs;
    public uint BytesInFlight;
    public uint Cwnd;
    public uint SndWnd;
    public uint RcvWnd;
    public uint RcvBuf;
    public ulong BytesOut;
    public ulong BytesIn;
    public uint BytesReordered;
    public uint BytesRetrans;
    public uint FastRetrans;
    public uint DupAcksIn;
    public uint TimeoutEpisodes;
    public byte SynRetrans;
    public uint SndLimTransRwin;
    public uint SndLimTimeRwin;
    public ulong SndLimBytesRwin;
    public uint SndLimTransCwnd;
    public uint SndLimTimeCwnd;
    public ulong SndLimBytesCwnd;
    public uint SndLimTransSnd;
    public uint SndLimTimeSnd;
    public ulong SndLimBytesSnd;
}

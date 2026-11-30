using System.Runtime.InteropServices;

namespace NetworkTester.Spike.Interop;

/// <summary><c>WSAMSG</c> (ws2def.h), the argument of <c>WSARecvMsg</c>.</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct WsaMsg
{
    public byte* Name;
    public int NameLength;
    public WsaBuf* Buffers;
    public uint BufferCount;
    public WsaBuf Control;
    public uint Flags;
}

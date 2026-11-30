using System.Runtime.InteropServices;

namespace NetworkTester.Spike.Interop;

/// <summary><c>WSABUF</c> (ws2def.h).</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct WsaBuf
{
    public uint Length;
    public byte* Buffer;
}

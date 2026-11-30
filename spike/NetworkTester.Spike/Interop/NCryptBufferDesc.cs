using System.Runtime.InteropServices;

namespace NetworkTester.Spike.Interop;

/// <summary><c>NCryptBufferDesc</c> / <c>BCryptBufferDesc</c> (bcrypt.h).</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct NCryptBufferDesc
{
    public uint Version;
    public uint BufferCount;
    public NCryptBuffer* Buffers;
}

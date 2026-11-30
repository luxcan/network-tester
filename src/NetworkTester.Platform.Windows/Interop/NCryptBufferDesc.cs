using System.Runtime.InteropServices;

namespace NetworkTester.Platform.Windows.Interop;

/// <summary><c>NCryptBufferDesc</c> (bcrypt.h).</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct NCryptBufferDesc
{
    public uint Version;
    public uint BufferCount;
    public NCryptBuffer* Buffers;
}

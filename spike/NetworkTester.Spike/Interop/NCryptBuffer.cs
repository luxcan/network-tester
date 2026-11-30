using System.Runtime.InteropServices;

namespace NetworkTester.Spike.Interop;

/// <summary><c>NCryptBuffer</c> / <c>BCryptBuffer</c> (bcrypt.h).</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct NCryptBuffer
{
    public uint Length;
    public uint BufferType;
    public void* Buffer;
}

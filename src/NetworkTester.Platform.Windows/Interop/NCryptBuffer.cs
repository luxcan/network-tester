using System.Runtime.InteropServices;

namespace NetworkTester.Platform.Windows.Interop;

/// <summary><c>NCryptBuffer</c> (bcrypt.h).</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct NCryptBuffer
{
    public uint Length;
    public uint BufferType;
    public void* Buffer;
}

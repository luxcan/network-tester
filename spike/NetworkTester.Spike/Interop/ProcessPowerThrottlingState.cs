using System.Runtime.InteropServices;

namespace NetworkTester.Spike.Interop;

/// <summary><c>PROCESS_POWER_THROTTLING_STATE</c> (processthreadsapi.h).</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct ProcessPowerThrottlingState
{
    public uint Version;
    public uint ControlMask;
    public uint StateMask;
}

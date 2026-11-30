using System.Runtime.InteropServices;

namespace NetworkTester.Spike.Interop;

/// <summary><c>SYSTEM_POWER_STATUS</c> (winbase.h).</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct SystemPowerStatus
{
    public byte AcLineStatus;
    public byte BatteryFlag;
    public byte BatteryLifePercent;
    public byte SystemStatusFlag;
    public int BatteryLifeTime;
    public int BatteryFullLifeTime;
}

using System.Runtime.InteropServices;

namespace NetworkTester.Platform.Windows.Interop;

/// <summary>
/// The Network List Manager's cost interface (PRP 14 § 4): <c>NetworkListManager</c> (CLSID
/// DCB00C01-570F-4A9B-8D69-199FDBA5723B) as <c>INetworkCostManager</c> (IID DCB00008-570F-4A9B-8D69-199FDBA5723B).
/// Metered = any of FIXED (0x2), VARIABLE (0x4), OVERDATALIMIT (0x10000) or ROAMING (0x40000); UNRESTRICTED (0x1)
/// alone is not. <c>NLM_SOCKADDR</c> is a 128-byte buffer holding a SOCKADDR_IN or SOCKADDR_IN6.
/// </summary>
internal static class NetworkListManager
{
    public const int SockAddrBytes = 128;
    public const uint CostFixed = 0x2;
    public const uint CostVariable = 0x4;
    public const uint CostOverDataLimit = 0x10000;
    public const uint CostRoaming = 0x40000;
    public const uint MeteredMask = CostFixed | CostVariable | CostOverDataLimit | CostRoaming;

    public static readonly Guid ClassId = new("DCB00C01-570F-4A9B-8D69-199FDBA5723B");

    [ComImport]
    [Guid("DCB00008-570F-4A9B-8D69-199FDBA5723B")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface INetworkCostManager
    {
        /// <summary><paramref name="destination"/> = an NLM_SOCKADDR, or 0 for the machine-wide cost.</summary>
        void GetCost(out uint cost, nint destination);

        void GetDataPlanStatus(nint status, nint destination);

        void SetDestinationAddresses(uint length, nint destinations, [MarshalAs(UnmanagedType.Bool)] bool append);
    }
}

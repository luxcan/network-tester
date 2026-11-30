using System.Runtime.InteropServices;

namespace NetworkTester.Platform.Windows.Interop;

/// <summary>
/// ntdll, kernel32, iphlpapi, wlanapi, wtsapi32 and powrprof calls for host metrics (PRP 13 § 4 Library notes). All of
/// them work without admin; none names a localised performance counter.
/// </summary>
internal static partial class HostMetricsNativeMethods
{
    public const int SystemProcessorPerformanceInformation = 8;
    public const int StatusSuccess = 0;
    public const int StatusInfoLengthMismatch = unchecked((int)0xC0000004);

    public const uint NoError = 0;
    public const uint AfInet = 2;
    public const uint AfInet6 = 23;

    public const uint WlanClientVersion = 2;
    public const int WlanIntfOpcodeCurrentConnection = 7;

    /// <summary>WLAN_CONNECTION_ATTRIBUTES.wlanAssociationAttributes.wlanSignalQuality (0–100), after the 256-char profile name.</summary>
    public const int WlanSignalQualityOffset = 576;

    public const int WtsCurrentSession = -1;
    public const int WtsSessionInfoEx = 25;
    public const uint WtsInfoExLevel1 = 1;
    public const int WtsSessionStateLock = 0;

    [LibraryImport("ntdll.dll")]
    public static unsafe partial int NtQuerySystemInformation(int systemInformationClass, void* systemInformation, uint systemInformationLength, out uint returnLength);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetProcessTimes(nint process, out long creationTime, out long exitTime, out long kernelTime, out long userTime);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetThreadTimes(nint thread, out long creationTime, out long exitTime, out long kernelTime, out long userTime);

    [LibraryImport("iphlpapi.dll")]
    public static unsafe partial uint GetBestInterfaceEx(byte* destinationAddress, out uint bestIfIndex);

    [LibraryImport("iphlpapi.dll")]
    public static partial uint GetIfEntry2(ref MibIfRow2 row);

    [LibraryImport("iphlpapi.dll")]
    public static partial uint GetUdpStatisticsEx(out MibUdpStats statistics, uint family);

    [LibraryImport("iphlpapi.dll")]
    public static partial uint GetTcpStatisticsEx(out MibTcpStats statistics, uint family);

    [LibraryImport("wlanapi.dll")]
    public static partial uint WlanOpenHandle(uint clientVersion, nint reserved, out uint negotiatedVersion, out nint clientHandle);

    [LibraryImport("wlanapi.dll")]
    public static partial uint WlanCloseHandle(nint clientHandle, nint reserved);

    [LibraryImport("wlanapi.dll")]
    public static partial uint WlanQueryInterface(
        nint clientHandle, in Guid interfaceGuid, int opCode, nint reserved, out uint dataSize, out nint data, out int opcodeValueType);

    [LibraryImport("wlanapi.dll")]
    public static partial void WlanFreeMemory(nint memory);

    [LibraryImport("wtsapi32.dll", EntryPoint = "WTSQuerySessionInformationW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool WtsQuerySessionInformation(nint server, int sessionId, int infoClass, out nint buffer, out uint bytesReturned);

    [LibraryImport("wtsapi32.dll", EntryPoint = "WTSFreeMemory")]
    public static partial void WtsFreeMemory(nint memory);

    [LibraryImport("powrprof.dll")]
    public static partial uint PowerGetActiveScheme(nint userRootPowerKey, out nint activePolicyGuid);

    [LibraryImport("powrprof.dll")]
    public static unsafe partial uint PowerReadFriendlyName(
        nint rootPowerKey, in Guid schemeGuid, nint subGroupOfPowerSettingsGuid, nint powerSettingGuid, byte* buffer, ref uint bufferSize);

    [LibraryImport("kernel32.dll")]
    public static partial nint LocalFree(nint memory);

    /// <summary>SYSTEM_PROCESSOR_PERFORMANCE_INFORMATION (48 B): KernelTime INCLUDES IdleTime (G2).</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct ProcessorPerformance
    {
        public long IdleTime;
        public long KernelTime;
        public long UserTime;
        public long Reserved1;
        public long Reserved2;
        public uint Reserved3;
    }

    /// <summary>
    /// WTSINFOEXW (232 B on x64; checked by a test): Level, then the union, which is 8-byte aligned because
    /// WTSINFOEX_LEVEL1_W holds LARGE_INTEGERs, so <see cref="WtsInfoExLevel1W.SessionFlags"/> sits at offset 16, not 12.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct WtsInfoEx
    {
        public uint Level;
        public WtsInfoExLevel1W Data;
    }

    /// <summary>WTSINFOEX_LEVEL1_W. SessionFlags: WTS_SESSIONSTATE_LOCK (0), UNLOCK (1), UNKNOWN (−1).</summary>
    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct WtsInfoExLevel1W
    {
        public uint SessionId;
        public int SessionState;
        public int SessionFlags;
        public fixed ushort WinStationName[33];
        public fixed ushort UserName[21];
        public fixed ushort DomainName[18];
        public long LogonTime;
        public long ConnectTime;
        public long DisconnectTime;
        public long LastInputTime;
        public long CurrentTime;
        public uint IncomingBytes;
        public uint OutgoingBytes;
        public uint IncomingFrames;
        public uint OutgoingFrames;
        public uint IncomingCompressedBytes;
        public uint OutgoingCompressedBytes;
    }

    /// <summary>MIB_UDPSTATS.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct MibUdpStats
    {
        public uint InDatagrams;
        public uint NoPorts;
        public uint InErrors;
        public uint OutDatagrams;
        public uint NumAddrs;
    }

    /// <summary>MIB_TCPSTATS (15 DWORDs; the first is the RTO algorithm union).</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct MibTcpStats
    {
        public uint RtoAlgorithm;
        public uint RtoMin;
        public uint RtoMax;
        public uint MaxConn;
        public uint ActiveOpens;
        public uint PassiveOpens;
        public uint AttemptFails;
        public uint EstabResets;
        public uint CurrEstab;
        public uint InSegs;
        public uint OutSegs;
        public uint RetransSegs;
        public uint InErrs;
        public uint OutRsts;
        public uint NumConns;
    }

    /// <summary>MIB_IF_ROW2 (1,352 B on x64; sizes and offsets are checked by a test). The strings are UTF-16 code units, NUL-terminated.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct MibIfRow2
    {
        public const int MaxStringChars = 257;
        public const int MaxPhysicalAddressBytes = 32;

        public ulong InterfaceLuid;
        public uint InterfaceIndex;
        public Guid InterfaceGuid;
        public fixed ushort Alias[MaxStringChars];
        public fixed ushort Description[MaxStringChars];
        public uint PhysicalAddressLength;
        public fixed byte PhysicalAddress[MaxPhysicalAddressBytes];
        public fixed byte PermanentPhysicalAddress[MaxPhysicalAddressBytes];
        public uint Mtu;
        public uint Type;
        public int TunnelType;
        public int MediaType;
        public int PhysicalMediumType;
        public int AccessType;
        public int DirectionType;
        public byte InterfaceAndOperStatusFlags;
        public int OperStatus;
        public int AdminStatus;
        public int MediaConnectState;
        public Guid NetworkGuid;
        public int ConnectionType;
        public ulong TransmitLinkSpeed;
        public ulong ReceiveLinkSpeed;
        public ulong InOctets;
        public ulong InUcastPkts;
        public ulong InNUcastPkts;
        public ulong InDiscards;
        public ulong InErrors;
        public ulong InUnknownProtos;
        public ulong InUcastOctets;
        public ulong InMulticastOctets;
        public ulong InBroadcastOctets;
        public ulong OutOctets;
        public ulong OutUcastPkts;
        public ulong OutNUcastPkts;
        public ulong OutDiscards;
        public ulong OutErrors;
        public ulong OutUcastOctets;
        public ulong OutMulticastOctets;
        public ulong OutBroadcastOctets;
        public ulong OutQLen;
    }
}

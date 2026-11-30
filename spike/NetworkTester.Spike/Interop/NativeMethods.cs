using System.Runtime.InteropServices;

namespace NetworkTester.Spike.Interop;

/// <summary>
/// Every P/Invoke the spike uses. Option numbers and control codes are taken from the Windows SDK 10.0.19041.0
/// headers (<c>ws2ipdef.h</c>, <c>mstcpip.h</c>, <c>ws2def.h</c>, <c>winsock2.h</c>) and recorded in the report.
/// </summary>
internal static unsafe partial class NativeMethods
{
    public const uint CreateWaitableTimerHighResolution = 0x2;
    public const uint TimerAllAccess = 0x1F0003;
    public const uint Infinite = 0xFFFFFFFF;
    public const uint WaitObject0 = 0;

    public const int ProcessPowerThrottling = 4;
    public const uint ProcessPowerThrottlingCurrentVersion = 1;
    public const uint ProcessPowerThrottlingExecutionSpeed = 0x1;
    public const uint ProcessPowerThrottlingIgnoreTimerResolution = 0x4;

    // ws2ipdef.h (SDK 10.0.19041.0)
    public const int IpTos = 3;
    public const int IpTtl = 4;
    public const int IpRecvTtl = 21;
    public const int IpRecvTos = 40;
    public const int Ipv6UnicastHops = 4;
    public const int Ipv6HopLimit = 21;
    public const int Ipv6Tclass = 39;
    public const int Ipv6RecvTclass = 40;

    // mstcpip.h: SIO_TCP_INFO = _WSAIORW(IOC_VENDOR, 39); ws2ipdef.h: SIO_IDEAL_SEND_BACKLOG_QUERY = _IOR('t', 123, ULONG)
    public const uint SioTcpInfo = 0xC0000000 | 0x18000000 | 39;
    public const uint SioIdealSendBacklogQuery = 0x40000000 | (4 << 16) | ('t' << 8) | 123;

    // ws2def.h / mswsock.h: SIO_GET_EXTENSION_FUNCTION_POINTER = _WSAIORW(IOC_WS2, 6); WSAID_WSARECVMSG
    public const uint SioGetExtensionFunctionPointer = 0xC0000000 | 0x08000000 | 6;
    public static readonly Guid WsaIdWsaRecvMsg = new("f689d7c8-6f1f-436b-8a53-e54fe351c322");

    [LibraryImport("kernel32.dll", EntryPoint = "CreateWaitableTimerExW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint CreateWaitableTimerEx(nint timerAttributes, string? timerName, uint flags, uint desiredAccess);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetWaitableTimerEx(nint timer, in long dueTime, int period, nint completionRoutine, nint argToCompletionRoutine, nint wakeContext, uint tolerableDelay);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    public static partial uint WaitForSingleObject(nint handle, uint milliseconds);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool CloseHandle(nint handle);

    [LibraryImport("kernel32.dll")]
    public static partial nint GetCurrentProcess();

    [LibraryImport("kernel32.dll")]
    public static partial nint GetCurrentThread();

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetProcessInformation(nint process, int processInformationClass, ref ProcessPowerThrottlingState information, uint size);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetThreadTimes(nint thread, out long creationTime, out long exitTime, out long kernelTime, out long userTime);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetSystemPowerStatus(out SystemPowerStatus status);

    // Exported by KernelBase (api-ms-win-core-sysinfo-l1-2-4), not by kernel32.
    [LibraryImport("kernelbase.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetSystemTimeAdjustmentPrecise(out ulong timeAdjustment, out ulong timeIncrement, [MarshalAs(UnmanagedType.Bool)] out bool timeAdjustmentDisabled);

    [LibraryImport("kernel32.dll")]
    public static partial nint LocalFree(nint memory);

    [LibraryImport("powrprof.dll")]
    public static partial uint PowerGetActiveScheme(nint userRootPowerKey, out nint activePolicyGuid);

    [LibraryImport("w32time.dll", StringMarshalling = StringMarshalling.Utf16)]
    public static partial uint W32TimeQueryNTPProviderStatus(string? server, uint flags, string provider, out nint providerData);

    [LibraryImport("w32time.dll")]
    public static partial void W32TimeBufferFree(nint buffer);

    public const uint NCryptOverwriteKeyFlag = 0x80;
    public const uint NCryptBufferPkcsKeyName = 45;

    [LibraryImport("ncrypt.dll", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int NCryptOpenStorageProvider(out nint provider, string providerName, uint flags);

    [LibraryImport("ncrypt.dll", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int NCryptImportKey(nint provider, nint importKey, string blobType, NCryptBufferDesc* parameters, out nint key, byte* data, uint dataLength, uint flags);

    [LibraryImport("ncrypt.dll")]
    public static partial int NCryptFreeObject(nint handle);

    [LibraryImport("ws2_32.dll", SetLastError = true)]
    public static partial int WSAIoctl(nint socket, uint ioControlCode, void* inBuffer, uint inBufferLength, void* outBuffer, uint outBufferLength, out uint bytesReturned, nint overlapped, nint completionRoutine);

    [LibraryImport("ws2_32.dll")]
    public static partial int WSAGetLastError();
}

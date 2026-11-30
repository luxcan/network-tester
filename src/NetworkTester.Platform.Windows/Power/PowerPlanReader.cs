using System.Runtime.InteropServices;
using NetworkTester.Platform.Windows.Interop;

namespace NetworkTester.Platform.Windows.Power;

/// <summary>
/// The active power plan's name (contracts gap C-G11, PRP 13): the four built-in schemes by GUID, in English whatever
/// the Windows language, any other scheme by <c>PowerReadFriendlyName</c>. Read-only; "Unknown" when Windows does not say.
/// </summary>
internal static class PowerPlanReader
{
    public const string Unknown = "Unknown";

    private const int MaxNameBytes = 1_024;

    private static readonly Dictionary<Guid, string> s_known = new()
    {
        [new Guid("381b4222-f694-41f0-9685-ff5bb260df2e")] = "Balanced",
        [new Guid("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c")] = "High performance",
        [new Guid("a1841308-3541-4fab-bc81-f71556f20b4a")] = "Power saver",
        [new Guid("e9a42b02-d5df-448d-aa00-03f14749eb61")] = "Ultimate Performance",
    };

    /// <summary>The name for a scheme GUID when it is a built-in one; null otherwise.</summary>
    public static string? KnownName(Guid scheme) => s_known.GetValueOrDefault(scheme);

    public static unsafe string ActivePlanName()
    {
        if (HostMetricsNativeMethods.PowerGetActiveScheme(0, out var pointer) != HostMetricsNativeMethods.NoError || pointer == 0)
        {
            return Unknown;
        }

        Guid scheme;
        try
        {
            scheme = Marshal.PtrToStructure<Guid>(pointer);
        }
        finally
        {
            HostMetricsNativeMethods.LocalFree(pointer);
        }

        if (KnownName(scheme) is { } known)
        {
            return known;
        }

        var buffer = stackalloc byte[MaxNameBytes];
        var size = (uint)MaxNameBytes;
        if (HostMetricsNativeMethods.PowerReadFriendlyName(0, scheme, 0, 0, buffer, ref size) != HostMetricsNativeMethods.NoError || size < sizeof(char))
        {
            return Unknown;
        }

        var name = new string((char*)buffer, 0, (int)(size / sizeof(char))).TrimEnd('\0');
        return name.Length > 0 ? name : Unknown;
    }
}

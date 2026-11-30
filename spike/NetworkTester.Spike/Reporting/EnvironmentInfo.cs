using System.Globalization;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32;
using NetworkTester.Spike.Interop;

namespace NetworkTester.Spike.Reporting;

/// <summary>
/// The report's environment row: OS edition, build.UBR, CPU, cores, power plan, NIC type and speed, display
/// language, power source, elevation. Never a name or an address (G16). Named EnvironmentInfo, not Environment,
/// so it does not shadow <see cref="System.Environment"/>.
/// </summary>
internal static class EnvironmentInfo
{
    private const string CurrentVersionKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";

    public static string OsBuild { get; } = ReadOsBuild();

    public static bool IsElevated()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    public static Dictionary<string, string> Collect()
    {
        using var key = Registry.LocalMachine.OpenSubKey(CurrentVersionKey);
        using var cpu = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
        var build = int.TryParse(key?.GetValue("CurrentBuild") as string, CultureInfo.InvariantCulture, out var b) ? b : 0;
        var productName = key?.GetValue("ProductName") as string ?? "unknown";
        if (build >= 22000)
        {
            productName = productName.Replace("Windows 10", "Windows 11", StringComparison.Ordinal);
        }

        return new Dictionary<string, string>
        {
            ["Edition"] = $"{productName} ({key?.GetValue("EditionID")}, {key?.GetValue("InstallationType")})",
            ["DisplayVersion"] = key?.GetValue("DisplayVersion") as string ?? "unknown",
            ["Build.UBR"] = OsBuild,
            ["CPU"] = (cpu?.GetValue("ProcessorNameString") as string ?? "unknown").Trim(),
            ["Logical cores"] = Environment.ProcessorCount.ToString(CultureInfo.InvariantCulture),
            ["Power plan"] = PowerPlan(),
            ["Power source"] = PowerSource(),
            ["NIC"] = Nics(),
            ["Display language"] = CultureInfo.CurrentUICulture.Name,
            ["Elevated"] = IsElevated() ? "yes" : "no",
            [".NET runtime"] = RuntimeInformation.FrameworkDescription,
        };
    }

    private static string ReadOsBuild()
    {
        using var key = Registry.LocalMachine.OpenSubKey(CurrentVersionKey);
        var build = key?.GetValue("CurrentBuild") as string ?? Environment.OSVersion.Version.Build.ToString(CultureInfo.InvariantCulture);
        var ubr = key?.GetValue("UBR") is int u ? u.ToString(CultureInfo.InvariantCulture) : "0";
        return $"10.0.{build}.{ubr}";
    }

    private static string PowerPlan()
    {
        if (NativeMethods.PowerGetActiveScheme(0, out var pointer) != 0)
        {
            return "unknown";
        }

        try
        {
            var guid = Marshal.PtrToStructure<Guid>(pointer);
            var name = guid.ToString() switch
            {
                "381b4222-f694-41f0-9685-ff5bb260df2e" => "Balanced",
                "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c" => "High performance",
                "a1841308-3541-4fab-bc81-f71556f20b4a" => "Power saver",
                "e9a42b02-d5df-448d-aa00-03f14749eb61" => "Ultimate performance",
                _ => "custom",
            };
            return $"{name} ({guid})";
        }
        finally
        {
            NativeMethods.LocalFree(pointer);
        }
    }

    private static string PowerSource()
    {
        if (!NativeMethods.GetSystemPowerStatus(out var status))
        {
            return "unknown";
        }

        var line = status.AcLineStatus switch { 0 => "battery", 1 => "AC", _ => "unknown" };
        var battery = status.BatteryFlag == 128 ? "no battery" : $"battery {status.BatteryLifePercent} %";
        return $"{line}, {battery}";
    }

    private static string Nics()
    {
        var nics = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up
                && n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel))
            .Where(n => n.Speed > 0)
            .GroupBy(n => $"{n.NetworkInterfaceType} {n.Speed / 1_000_000} Mbit/s")
            .Select(g => g.Count() == 1 ? g.Key : $"{g.Key} x{g.Count()}")
            .ToList();
        return nics.Count == 0 ? "none up" : string.Join("; ", nics);
    }
}

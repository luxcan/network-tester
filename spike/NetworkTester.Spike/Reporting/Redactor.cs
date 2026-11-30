using System.Net;
using System.Text.RegularExpressions;

namespace NetworkTester.Spike.Reporting;

/// <summary>
/// G16: nothing the spike writes may identify a site. Replaces the machine name, the user and domain names, the
/// user-profile path and every IPv4/IPv6 literal that is not loopback or unspecified with <c>&lt;redacted&gt;</c>.
/// </summary>
internal static partial class Redactor
{
    public const string Mark = "<redacted>";

    private static readonly string? s_machineGuid = ReadMachineGuid();

    public static string Apply(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var result = text;
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (profile.Length > 0)
        {
            result = result.Replace(profile, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
            result = result.Replace(profile.Replace('\\', '/'), "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
            result = result.Replace(profile.Replace("\\", "\\\\", StringComparison.Ordinal), "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
        }

        // CNG key file names end in the MachineGuid, which identifies the PC.
        if (s_machineGuid is { Length: > 0 } machineGuid)
        {
            result = result.Replace(machineGuid, "<machine-guid>", StringComparison.OrdinalIgnoreCase);
        }

        foreach (var name in Names())
        {
            result = Regex.Replace(result, $@"(?<![A-Za-z0-9]){Regex.Escape(name)}(?![A-Za-z0-9])", Mark, RegexOptions.IgnoreCase);
        }

        result = Ipv4().Replace(result, m => IsSafe(m.Value) ? m.Value : Mark);
        result = Ipv6().Replace(result, m => IsSafe(m.Value) ? m.Value : Mark);
        return result;
    }

    private static IEnumerable<string> Names()
    {
        string[] candidates = [Environment.MachineName, Environment.UserName, Environment.UserDomainName];
        return candidates.Where(n => n.Length >= 3).Distinct(StringComparer.OrdinalIgnoreCase);
    }

    private static string? ReadMachineGuid()
    {
        using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography");
        return key?.GetValue("MachineGuid") as string;
    }

    private static bool IsSafe(string literal)
    {
        var bare = literal.Split('%')[0];
        if (!IPAddress.TryParse(bare, out var address))
        {
            return true;
        }

        return IPAddress.IsLoopback(address)
            || address.Equals(IPAddress.Any)
            || address.Equals(IPAddress.IPv6Any)
            || address.Equals(IPAddress.Broadcast);
    }

    [GeneratedRegex(@"(?<![\d.])(?:\d{1,3}\.){3}\d{1,3}(?![\d.])")]
    private static partial Regex Ipv4();

    [GeneratedRegex(@"(?<![\w:])[0-9A-Fa-f]{0,4}(?::[0-9A-Fa-f]{0,4}){2,7}(?:%\d+)?(?![\w:])")]
    private static partial Regex Ipv6();
}

using System.Collections;
using System.Reflection;

namespace NetworkTester.Spike.Proofs;

/// <summary>
/// Read-only access to Windows Defender Firewall through COM <c>HNetCfg.FwPolicy2</c> (no elevation). Matching by
/// program path is case-insensitive with environment variables expanded (G8), never by the localised rule name.
/// </summary>
internal static class FirewallRules
{
    public static object Policy()
    {
        var type = Type.GetTypeFromProgID("HNetCfg.FwPolicy2", throwOnError: true)!;
        return Activator.CreateInstance(type)!;
    }

    public static object? Get(object target, string property, params object[] arguments) =>
        target.GetType().InvokeMember(property, BindingFlags.GetProperty, null, target, arguments, System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Every rule whose ApplicationName resolves to <paramref name="programPath"/>, as "dir proto profile action name".</summary>
    public static List<string> ForProgram(string programPath)
    {
        var wanted = Path.GetFullPath(programPath);
        var rules = (IEnumerable)Get(Policy(), "Rules")!;
        var matches = new List<string>();
        foreach (var rule in rules)
        {
            var application = Get(rule, "ApplicationName") as string;
            if (application is null)
            {
                continue;
            }

            var expanded = Environment.ExpandEnvironmentVariables(application);
            if (string.Equals(expanded, wanted, StringComparison.OrdinalIgnoreCase))
            {
                matches.Add(Describe(rule));
            }
        }

        return matches;
    }

    public static string Describe(object rule)
    {
        var direction = Convert.ToInt32(Get(rule, "Direction"), System.Globalization.CultureInfo.InvariantCulture) == 1 ? "In" : "Out";
        var protocol = Convert.ToInt32(Get(rule, "Protocol"), System.Globalization.CultureInfo.InvariantCulture) switch { 6 => "TCP", 17 => "UDP", 256 => "Any", var p => p.ToString(System.Globalization.CultureInfo.InvariantCulture) };
        var action = Convert.ToInt32(Get(rule, "Action"), System.Globalization.CultureInfo.InvariantCulture) == 1 ? "Allow" : "Block";
        var profiles = Convert.ToInt32(Get(rule, "Profiles"), System.Globalization.CultureInfo.InvariantCulture);
        return $"{direction} {protocol} profiles=0x{profiles:X} {action} enabled={Get(rule, "Enabled")} name=\"{Get(rule, "Name")}\" program=\"{Get(rule, "ApplicationName")}\" grouping=\"{Get(rule, "Grouping")}\"";
    }
}

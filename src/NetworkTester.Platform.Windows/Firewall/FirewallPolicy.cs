using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;

namespace NetworkTester.Platform.Windows.Firewall;

/// <summary>
/// Read-only Windows Defender Firewall policy through COM <c>HNetCfg.FwPolicy2</c> (no administrator rights), late-bound
/// through IDispatch as the Spike proved it (PRP 20 § 4: no vtable declarations to get wrong). Only reads; every COM
/// object it touched is released.
/// </summary>
internal static class FirewallPolicy
{
    private const string ProgId = "HNetCfg.FwPolicy2";

    /// <summary>NET_FW_PROFILE_TYPE2 bits, in the order the texts list them.</summary>
    private static readonly (int Bit, string Name)[] s_profiles = [(1, "Domain"), (2, "Private"), (4, PublicProfile)];

    public const string PublicProfile = "Public";

    /// <summary>The current profile types and, of those, the ones whose firewall is on.</summary>
    public static (IReadOnlyList<string> Current, IReadOnlyList<string> Enabled) Profiles()
    {
        var policy = Create();
        try
        {
            var bits = Convert.ToInt32(Get(policy, "CurrentProfileTypes"), CultureInfo.InvariantCulture);
            var current = new List<string>();
            var enabled = new List<string>();
            foreach (var (bit, name) in s_profiles)
            {
                if ((bits & bit) == 0)
                {
                    continue;
                }

                current.Add(name);
                if (Get(policy, "FirewallEnabled", bit) is true)
                {
                    enabled.Add(name);
                }
            }

            return (current, enabled);
        }
        finally
        {
            Release(policy);
        }
    }

    /// <summary>The name of every rule (both directions) whose program is <paramref name="exePath"/> (<see cref="FirewallRulePathMatcher"/>).</summary>
    public static IReadOnlyList<string> RuleNamesForProgram(string exePath)
    {
        var policy = Create();
        object? rules = null;
        try
        {
            rules = Get(policy, "Rules");
            var names = new List<string>();
            if (rules is not IEnumerable all)
            {
                return names;
            }

            foreach (var rule in all)
            {
                try
                {
                    if (FirewallRulePathMatcher.Matches(Get(rule, "ApplicationName") as string, exePath))
                    {
                        names.Add(Get(rule, "Name") as string ?? string.Empty);
                    }
                }
                finally
                {
                    Release(rule);
                }
            }

            return names;
        }
        finally
        {
            Release(rules);
            Release(policy);
        }
    }

    private static object Create()
    {
        var type = Type.GetTypeFromProgID(ProgId, throwOnError: true)!;
        return Activator.CreateInstance(type) ?? throw new InvalidOperationException("HNetCfg.FwPolicy2 could not be created.");
    }

    private static object? Get(object target, string property, params object[] arguments) =>
        target.GetType().InvokeMember(property, BindingFlags.GetProperty, null, target, arguments, CultureInfo.InvariantCulture);

    private static void Release(object? com)
    {
        if (com is not null && Marshal.IsComObject(com))
        {
            Marshal.FinalReleaseComObject(com);
        }
    }
}

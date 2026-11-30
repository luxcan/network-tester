using NetworkTester.Engine.Platform;

namespace NetworkTester.Platform.Windows.Firewall;

/// <summary>Counts (and names) the rules whose program is this exe, read-only through <see cref="FirewallPolicy"/>.</summary>
public sealed class WindowsFirewallRuleReader : IFirewallRuleReader
{
    public int CountRulesForProgram(string exePath) => RuleNamesForProgram(exePath).Count;

    /// <summary>The rule names, for the "could not be removed" line.</summary>
    internal static IReadOnlyList<string> RuleNamesForProgram(string exePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(exePath);
        return FirewallPolicy.RuleNamesForProgram(exePath);
    }
}

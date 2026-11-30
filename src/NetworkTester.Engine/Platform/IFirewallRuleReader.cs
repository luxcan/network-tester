namespace NetworkTester.Engine.Platform;

/// <summary>
/// Counts the Windows Firewall rules whose program is <c>exePath</c>, without administrator rights (before and after a
/// removal). Group Policy rules are counted too; they can never be deleted from here.
/// </summary>
public interface IFirewallRuleReader
{
    int CountRulesForProgram(string exePath);
}

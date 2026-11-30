namespace NetworkTester.Engine.Platform;

/// <summary>
/// Deletes every Windows Firewall rule whose program is <c>exePath</c> (FEATURES 2.7.7 "Remove from this PC"): one
/// administrator approval, then a read-only count of what is left. Never adds or changes a rule.
/// </summary>
public interface IFirewallRuleRemover
{
    Task<RemovalReport> RemoveRulesForProgramAsync(string exePath, CancellationToken ct);
}

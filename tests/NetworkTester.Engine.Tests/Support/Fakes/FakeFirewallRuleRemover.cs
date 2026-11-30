using System.Collections.Concurrent;
using NetworkTester.Engine.Platform;

namespace NetworkTester.Engine.Tests.Support.Fakes;

/// <summary>Records the program paths it was asked to remove rules for and answers <see cref="Report"/> (never touches the firewall).</summary>
internal sealed class FakeFirewallRuleRemover : IFirewallRuleRemover
{
    public ConcurrentQueue<string> Requests { get; } = new();

    public RemovalReport Report { get; set; } = new(2, 0, [], false, true, null);

    public Task<RemovalReport> RemoveRulesForProgramAsync(string exePath, CancellationToken ct)
    {
        Requests.Enqueue(exePath);
        return Task.FromResult(Report);
    }
}

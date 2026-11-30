using System.Collections.Concurrent;
using NetworkTester.Engine.Platform;

namespace NetworkTester.Engine.Tests.Support.Fakes;

/// <summary>Counts the rules a test put under each program path (compared without case); records every path it was asked about.</summary>
internal sealed class FakeFirewallRuleReader : IFirewallRuleReader
{
    public ConcurrentDictionary<string, int> Rules { get; } = new(StringComparer.OrdinalIgnoreCase);

    public ConcurrentQueue<string> Asked { get; } = new();

    public int CountRulesForProgram(string exePath)
    {
        Asked.Enqueue(exePath);
        return Rules.GetValueOrDefault(exePath);
    }
}

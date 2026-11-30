using NetworkTester.Engine.Platform;

namespace NetworkTester.Engine.Tests.Support.Fakes;

/// <summary>An <see cref="IFirewallInfo"/> that answers <see cref="Status"/> (unknown until a test sets it) or throws <see cref="FailWith"/>.</summary>
internal sealed class FakeFirewallInfo : IFirewallInfo
{
    public FirewallStatus Status { get; set; } = FirewallStatus.Unknown;

    public Exception? FailWith { get; set; }

    public int Calls { get; private set; }

    public static FirewallStatus Windows(bool publicProfile = false) =>
        new(FirewallStatus.WindowsFirewallName, true, FirewallStatus.SecurityCenterSource, publicProfile ? ["Public"] : ["Domain"], publicProfile);

    public static FirewallStatus ThirdParty(string product) =>
        new(product, false, FirewallStatus.SecurityCenterSource, ["Domain"], false);

    public Task<FirewallStatus> GetStatusAsync(CancellationToken ct)
    {
        Calls++;
        return FailWith is { } failure ? Task.FromException<FirewallStatus>(failure) : Task.FromResult(Status);
    }
}

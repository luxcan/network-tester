namespace NetworkTester.Engine.Platform;

/// <summary>
/// Who manages the firewall on this PC and which network profiles are current (FEATURES 2.7.7, PRP 20). Read-only, no
/// administrator rights; slow (WMI and COM), so callers run it off the UI thread.
/// </summary>
public interface IFirewallInfo
{
    Task<FirewallStatus> GetStatusAsync(CancellationToken ct);
}

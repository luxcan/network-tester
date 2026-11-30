namespace NetworkTester.Engine.Peers;

/// <summary>
/// Settings › Firewall "Reachable" (FEATURES 2.7.7): the most recent real inbound contact from a paired device since the
/// app started (in memory only, PRP 20 § 8 Q4), and "Check reachability", which asks a peer that can dial this device to
/// connect back to its control and data ports and say what it saw.
/// </summary>
public interface IReachabilityService
{
    ReachabilityInfo Current { get; }

    /// <summary>A new contact, a check started or ended, or the peers that could run a check changed. Raised on an engine thread.</summary>
    event EventHandler? Changed;

    /// <summary>One check through a peer that can dial this device (at most 20 s); its result is also in <see cref="Current"/>.</summary>
    Task<ReachabilityInfo> CheckAsync(CancellationToken ct);
}

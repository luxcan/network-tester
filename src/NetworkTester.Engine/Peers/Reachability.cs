namespace NetworkTester.Engine.Peers;

/// <summary>The Reachable column (FEATURES 2.2, Main.dc.html). PRP 14 adds the Degraded / Unreachable timing.</summary>
public enum Reachability
{
    Unknown,
    Up,
    Degraded,
    Unreachable,
    NotRunning,
    Revoked,
}

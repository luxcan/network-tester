namespace NetworkTester.Engine.Runners.PathMtu;

/// <summary>How one probed size ended (M-14): acknowledged, lost on every try, or refused by this device's own PMTU cache.</summary>
internal enum MtuTryOutcome
{
    Acked,
    TimedOut,
    LocalMessageSize,
}

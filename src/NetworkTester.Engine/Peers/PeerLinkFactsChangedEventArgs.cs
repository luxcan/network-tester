namespace NetworkTester.Engine.Peers;

/// <summary>The facts of one peer changed (or the set of peers did, with <see cref="Facts"/> null).</summary>
internal sealed class PeerLinkFactsChangedEventArgs(PeerLinkFacts? facts) : EventArgs
{
    public PeerLinkFacts? Facts { get; } = facts;
}

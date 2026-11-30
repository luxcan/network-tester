namespace NetworkTester.Engine.Pairing;

/// <summary>What Enter a code ended with.</summary>
public abstract record PairingOutcome
{
    private PairingOutcome()
    {
    }

    public sealed record Succeeded(PairedPeer Peer) : PairingOutcome;

    /// <summary><see cref="Text"/> is the exact user-facing sentence (protocol.md P-11); <see cref="TriesLeft"/> for a wrong code.</summary>
    public sealed record Failed(PairingFailure Failure, string Text, int? TriesLeft) : PairingOutcome;
}

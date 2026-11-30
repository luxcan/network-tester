namespace NetworkTester.Engine.Pairing;

/// <summary>The Show-a-code side's pairing window (protocol.md P-7.1–P-7.3, PairModal mockup states).</summary>
public abstract record PairingWindowState
{
    private PairingWindowState()
    {
    }

    public sealed record Off : PairingWindowState;

    /// <summary>"Waiting for the other device…" until <see cref="PairingCode.ExpiresUtc"/>.</summary>
    public sealed record Waiting(PairingCode Code) : PairingWindowState;

    /// <summary>"Branch-05 (10.50.0.9) is pairing…".</summary>
    public sealed record Contact(PairingCode Code, string FromAddress, string? FromName) : PairingWindowState;

    /// <summary>"A wrong code was tried from 10.50.0.9 · 4 tries left. After 5, pairing closes."</summary>
    public sealed record WrongTry(PairingCode Code, string FromAddress, int TriesLeft) : PairingWindowState;

    public sealed record Paired(PairedPeer Peer) : PairingWindowState;

    public sealed record Expired : PairingWindowState;

    /// <summary>After 5 wrong tries.</summary>
    public sealed record Closed(int WrongTries) : PairingWindowState;
}

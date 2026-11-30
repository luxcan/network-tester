namespace NetworkTester.Spike.Proofs.CPace;

/// <summary>What one simulated P-7 pairing exchange produced on each side.</summary>
internal sealed record ExchangeOutcome(bool InitiatorAborted, bool TagBVerified, bool TagAVerified, bool SameIsk, string Detail)
{
    public bool TagsVerified => TagAVerified && TagBVerified;
}

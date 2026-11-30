namespace NetworkTester.App.Features.Pairing;

/// <summary>What the Show a code tab draws (PRP 16 § 5 table), from <c>IPairingService.Window</c> and the countdown.</summary>
public enum PairShowState
{
    Off,
    Waiting,
    Contact,
    Paired,
    Expired,
    Closed,
}

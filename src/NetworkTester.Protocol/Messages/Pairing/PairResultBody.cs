namespace NetworkTester.Protocol.Messages.Pairing;

/// <summary>CPace step 8 (protocol.md P-7.5): the dial-back outcome and what the server saw.</summary>
public sealed record PairResultBody(DialBackResult DialBack, string ObservedSourceAddress, bool ViaNat, PairCanDial CanDial);

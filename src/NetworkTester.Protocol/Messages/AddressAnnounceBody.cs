namespace NetworkTester.Protocol.Messages;

/// <summary>"My address is now ..." on an authenticated peer link (protocol.md P-4.1); FQDN or IP.</summary>
public sealed record AddressAnnounceBody(string Address);

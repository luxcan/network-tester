namespace NetworkTester.Protocol.Messages;

/// <summary><c>Result.mtu</c> (protocol.md P-4.1).</summary>
public sealed record ResultMtuDto(int PathMtuBytes, int? LocalPmtuCacheBytes = null, bool? FragmentsPass = null, bool? IcmpSeen = null);

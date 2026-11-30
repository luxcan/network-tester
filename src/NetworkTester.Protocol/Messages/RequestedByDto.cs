namespace NetworkTester.Protocol.Messages;

/// <summary><c>TestRequest.requestedBy</c>: who asked, on which device (protocol.md P-4.1).</summary>
public sealed record RequestedByDto(string UserName, string DeviceName);

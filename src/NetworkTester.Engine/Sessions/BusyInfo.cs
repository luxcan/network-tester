namespace NetworkTester.Engine.Sessions;

/// <summary>Who holds a device's heavy lease and until when (<c>PeerStatus.busy</c>, <c>TestReject.busy</c>, P-9.3).</summary>
public sealed record BusyInfo(string UserName, string FromDevice, DateTimeOffset UntilUtc);

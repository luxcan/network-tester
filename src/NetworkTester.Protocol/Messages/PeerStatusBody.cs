namespace NetworkTester.Protocol.Messages;

/// <summary>Busy/heavy lease state, clock status and app version on a peer link (protocol.md P-4.1).</summary>
public sealed record PeerStatusBody(ClockStatusDto Clock, string AppVersion, bool Monitoring, BusyInfoDto? Busy = null);

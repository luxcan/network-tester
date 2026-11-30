using NetworkTester.Domain.Runs;

namespace NetworkTester.Protocol.Messages;

/// <summary>
/// <c>ResultAck.outcome</c> (protocol.md P-4.1). <see cref="StoppedAtMs"/> = the run time at which the user pressed Stop,
/// so the responder's copy reads "Stopped by a.lee at 0:14 · partial" too (added by PRP 08; optional, omitted when null).
/// </summary>
public sealed record OutcomeDto(RunState State, bool Partial, string? Reason = null, string? StoppedBy = null, long? StoppedAtMs = null);

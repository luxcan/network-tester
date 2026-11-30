using NetworkTester.Domain.Limits;

namespace NetworkTester.Protocol.Messages;

/// <summary>A refused test (protocol.md P-4.1, P-9.3); <see cref="Busy"/> only for <see cref="TestRejectReason.Busy"/>.</summary>
public sealed record TestRejectBody(TestRejectReason Reason, string Detail, BusyInfoDto? Busy = null);

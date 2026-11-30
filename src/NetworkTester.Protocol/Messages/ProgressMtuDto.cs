using NetworkTester.Domain.Specs;

namespace NetworkTester.Protocol.Messages;

/// <summary><c>Progress.mtu</c>: the size being tried and whether it was acknowledged (protocol.md P-4.1).</summary>
public sealed record ProgressMtuDto(TestDirection Direction, int SizeBytes, bool Acked);

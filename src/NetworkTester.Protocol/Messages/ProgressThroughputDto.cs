using NetworkTester.Domain.Specs;

namespace NetworkTester.Protocol.Messages;

/// <summary><c>Progress.throughput</c>: bytes received this second, in total and per stream (protocol.md P-4.1).</summary>
public sealed record ProgressThroughputDto(TestDirection Direction, long ReceivedBytes, IReadOnlyList<long> StreamBytes);

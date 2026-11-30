using NetworkTester.Domain.Specs;

namespace NetworkTester.Domain.Samples;

/// <summary>
/// Receiver-side bytes for one second of one direction. <see cref="StreamBytes"/> is a read-only list (not
/// <c>long[]</c>, CA1819), so two intervals compare it by reference (PRP 02 G4).
/// </summary>
public readonly record struct ThroughputInterval(
    TestDirection Direction,
    int Second,
    long ReceivedBytes,
    bool IsOmit,
    IReadOnlyList<long> StreamBytes);

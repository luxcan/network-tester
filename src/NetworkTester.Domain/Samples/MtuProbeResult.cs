using NetworkTester.Domain.Specs;

namespace NetworkTester.Domain.Samples;

/// <summary>
/// One path MTU probe try (M-14). <see cref="NoDf"/> marks the single fragment probe sent without Don't Fragment,
/// which is never part of the size search.
/// </summary>
public readonly record struct MtuProbeResult(
    TestDirection Direction,
    int SizeBytes,
    int Try,
    bool Acked,
    bool LocalMessageSize,
    bool IcmpSeen,
    bool NoDf);

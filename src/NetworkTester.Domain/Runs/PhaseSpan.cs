using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Specs;

namespace NetworkTester.Domain.Runs;

/// <summary>
/// A measuring phase's wall-clock span, for badges and findings only ("during HQ → Branch-02"). Connecting and
/// Saving are never measuring. <see cref="LoadDirection"/> is set for throughput phases; <see cref="TestRateMbps"/>
/// is 0 for latency phases. A host sample belongs to the span when its time is within [start, end] inclusive.
/// </summary>
public sealed record PhaseSpan(
    PhaseKind Kind,
    string ShortName,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    TestDirection? LoadDirection,
    int TestRateMbps)
{
    public bool Contains(long utcTicks) => utcTicks >= StartUtc.UtcTicks && utcTicks <= EndUtc.UtcTicks;
}

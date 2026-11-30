using NetworkTester.Domain.Specs;

namespace NetworkTester.Domain.Latency;

/// <summary>
/// One loss burst (an episode whose gap is at least 1 s, M-5) with wall-clock start and end. <see cref="Direction"/>
/// is set only when every probe of the episode was lost on that side.
/// </summary>
public sealed record LossEpisode(
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    int Probes,
    double GapMs,
    TestDirection? Direction);

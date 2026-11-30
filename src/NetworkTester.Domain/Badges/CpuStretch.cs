using NetworkTester.Domain.Runs;

namespace NetworkTester.Domain.Badges;

/// <summary>The worst run of busy-core seconds on one side: its peak and the measuring span it fell in.</summary>
internal sealed record CpuStretch(double PeakPct, PhaseSpan Span);

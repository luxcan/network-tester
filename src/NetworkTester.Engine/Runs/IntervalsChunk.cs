using NetworkTester.Domain.Latency;

namespace NetworkTester.Engine.Runs;

/// <summary>A decoded <c>Intervals1s</c> chunk: the per-second RTT intervals and the loaded spans stored with them.</summary>
internal sealed record IntervalsChunk(SecondInterval[] Seconds, LoadedSpan[] LoadedSpans);

using NetworkTester.Domain.Specs;

namespace NetworkTester.Engine.Runs;

/// <summary>The ONE loaded-span shape (snapshot, chunk codec, charts): initiator monotonic nanoseconds.</summary>
public readonly record struct LoadedSpan(long FromNs, long ToNs, TestDirection Direction);

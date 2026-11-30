using NetworkTester.Domain.Specs;

namespace NetworkTester.Engine.Runs;

/// <summary>
/// Which throughput direction loads the link, shared by the throughput runner (writer) and the echo runner (reader)
/// of one run (latency under load, M-13.1). Times are the initiator's monotonic nanoseconds.
/// </summary>
public interface ILoadContext
{
    /// <summary>A volatile read, once per probe.</summary>
    TestDirection? CurrentLoad { get; }

    /// <summary>The direction starts loading at <paramref name="fromNs"/> (after the omit).</summary>
    void MarkLoaded(TestDirection direction, long fromNs);

    void MarkIdle(long atNs);

    /// <summary>Closed spans, oldest first (the open one is not listed until <see cref="MarkIdle"/>).</summary>
    IReadOnlyList<LoadedSpan> Spans { get; }
}

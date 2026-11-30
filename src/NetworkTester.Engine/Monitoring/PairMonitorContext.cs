using Microsoft.Extensions.Logging;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Persistence;
using NetworkTester.Engine.Runs;
using NetworkTester.Engine.Timing;

namespace NetworkTester.Engine.Monitoring;

/// <summary>
/// What every <see cref="PairMonitor"/> of one engine shares: the link, how a segment's echo runs (PRP 09's runner
/// without the measurement mode, or a test's fake), the stores and clocks. <see cref="FirstStartDelay"/> and
/// <see cref="SegmentLength"/> replace the minute and hour alignment in tests only.
/// </summary>
internal sealed record PairMonitorContext(
    IMonitoringLink Link,
    Func<UdpEchoSpec, ITestSession, IProgress<RunSample>, CancellationToken, Task<TestRunnerOutput>> RunSegment,
    IMonotonicClock Clock,
    TimeProvider Time,
    IRollupStore Rollups,
    IRunStore Runs,
    IRawSampleGate RawGate,
    GapRecorder Gaps,
    LiveLinkBoard Board,
    ILogger Logger)
{
    public TimeSpan? FirstStartDelay { get; init; }

    public TimeSpan? SegmentLength { get; init; }
}

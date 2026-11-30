using System.Collections.Concurrent;
using NetworkTester.Domain.Latency;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Runs;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Support.Fakes;

/// <summary>
/// A scripted <see cref="ITestRunner"/> of any kind (PRP 22 Stage B): one report per "fake second" — an
/// <see cref="RunSample.EchoSecond"/> plus an <see cref="RunSample.EchoBatch"/> for echo, a
/// <see cref="RunSample.ThroughputSecond"/> for throughput — each fake second lasting <see cref="RealSecond"/> of real
/// time. Honours its token within one fake second and then returns its partial output (never throws on cancel).
/// </summary>
internal sealed class FakeTestRunner(TestKind kind) : ITestRunner
{
    private readonly TaskCompletionSource _firstSecond = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public TestKind Kind => kind;

    /// <summary>Real time per fake second; 5 ms by default so a 30 s Quick check takes 150 ms.</summary>
    public TimeSpan RealSecond { get; init; } = TimeSpan.FromMilliseconds(5);

    /// <summary>Null = the granted duration in whole seconds (1 for connect and MTU).</summary>
    public int? Seconds { get; init; }

    /// <summary>Runs until cancelled (Stop, app close) whatever the duration.</summary>
    public bool UntilCancelled { get; init; }

    /// <summary>How many echo reports each fake second sends (the snapshot test sends 10).</summary>
    public int ReportsPerSecond { get; init; } = 1;

    /// <summary>Thrown as soon as the runner starts: a runner fault (a socket error in a real runner).</summary>
    public Exception? FailWith { get; init; }

    public ConcurrentQueue<TestSpec> Granted { get; } = new();

    /// <summary>Completes when the first fake second has been reported: the run is under way.</summary>
    public Task FirstSecond => _firstSecond.Task;

    public async Task<TestRunnerOutput> RunAsync(TestSpec granted, ITestSession session, IProgress<RunSample> progress, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(granted);
        ArgumentNullException.ThrowIfNull(progress);
        Granted.Enqueue(granted);
        if (FailWith is { } failure)
        {
            throw failure;
        }

        var seconds = UntilCancelled ? int.MaxValue : Seconds ?? SecondsOf(granted);
        var done = 0;
        for (var second = 0; second < seconds && !ct.IsCancellationRequested; second++)
        {
            for (var report = 0; report < ReportsPerSecond; report++)
            {
                Report(progress, granted, second);
            }

            done++;
            _firstSecond.TrySetResult();
            try
            {
                await Task.Delay(RealSecond, ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        return new FakeOutput(kind, done);
    }

    private static int SecondsOf(TestSpec spec) => spec switch
    {
        UdpEchoSpec echo => Math.Max(1, (int)echo.Duration.TotalSeconds),
        TcpThroughputSpec throughput => Math.Max(1, (int)(throughput.Omit + throughput.DurationPerDirection).TotalSeconds),
        _ => 1,
    };

    private static void Report(IProgress<RunSample> progress, TestSpec granted, int second)
    {
        switch (granted)
        {
            case UdpEchoSpec echo:
                var sent = echo.RatePps;
                progress.Report(new RunSample.EchoSecond(
                    new SecondInterval(second, TestTimes.Start.AddSeconds(second), sent, sent, 0, 10.0, 12.4, 15.0, 0.5, 0.9, null),
                    new LiveCounters(sent * (second + 1), sent * (second + 1), 0, 0, 0, 0)));
                progress.Report(new RunSample.EchoBatch(
                    [.. Enumerable.Range(0, 3).Select(i => new EchoSample(
                        (uint)((second * 3) + i), SizeClass.Small, 72, ((second * 3) + i) * 20_000_000L, (((second * 3) + i) * 20_000_000L) + 12_000_000,
                        50_000, 1_000_000L * second, EchoStatus.Received, isWarmup: false, null))]));
                break;
            case TcpThroughputSpec throughput:
                progress.Report(new RunSample.ThroughputSecond(
                    new ThroughputInterval(throughput.Direction, second, 1_000_000, second < (int)throughput.Omit.TotalSeconds, [250_000, 250_000, 250_000, 250_000])));
                break;
            case TcpConnectSpec:
                progress.Report(new RunSample.ConnectDone(new ConnectAttempt(second, 1_500_000, ConnectOutcome.Connected, false)));
                break;
        }
    }

    /// <summary>The fake's raw result: the summary is left as it was (no analyser runs on fake data).</summary>
    private sealed record FakeOutput(TestKind TestKind, int SecondsDone) : TestRunnerOutput
    {
        public override TestKind Kind => TestKind;

        public override RunSummary ApplyTo(RunSummary summary, ResponderReport? peer) => summary;
    }
}

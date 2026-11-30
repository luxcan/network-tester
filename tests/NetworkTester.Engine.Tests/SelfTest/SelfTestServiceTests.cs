using System.Collections.Concurrent;
using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using NetworkTester.Domain.Activity;
using NetworkTester.Domain.Badges;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Control;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Persistence;
using NetworkTester.Engine.Runners.TcpThroughput;
using NetworkTester.Engine.Runners.UdpEcho;
using NetworkTester.Engine.Runs;
using NetworkTester.Engine.SelfTest;
using NetworkTester.Engine.Sessions;
using NetworkTester.Engine.Tests.Support.Echo;
using NetworkTester.Engine.Tests.Support.Fakes;
using NetworkTester.Engine.Timing;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.SelfTest;

public sealed class SelfTestServiceTests
{
    private const long Ms = 1_000_000;

    [Fact]
    public async Task RunAsync_WhileRunActive_Refused()
    {
        var harness = new Harness();
        harness.Runs.Active.Add(new IdleRunSession());

        var act = () => harness.Service.RunAsync("a.lee", CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("A test is running*");
        harness.EchoRunner.Calls.Should().Be(0);
    }

    [Fact]
    public async Task RunAsync_WhileHeavyLeaseHeld_Refused()
    {
        var harness = new Harness();
        harness.Lease.TryAcquire(RunId.New(), new BusyInfo("r.singh", "Branch-02", default), TimeSpan.FromMinutes(1)).Should().BeTrue();

        var act = () => harness.Service.RunAsync("a.lee", CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("A heavy test holds this PC*");
    }

    [Theory]
    [InlineData(5 * Ms, 0, 5.0)]
    [InlineData(1_000, 20_000, -1)]
    public async Task RunAsync_FakeRunners_FloorIsMaxOfJitterAndSchedulingError(long driftP99Ns, long swingNs, double expectedFloorMs)
    {
        var harness = new Harness
        {
            Echo = EchoOutputs.Steady(10_000, 1_000, swingNs: swingNs, drift: new ScheduleDriftStats(10_000, 0, Ms, driftP99Ns, driftP99Ns)),
        };

        var result = await harness.Service.RunAsync("a.lee", CancellationToken.None);

        result.Should().NotBeNull();
        result!.SchedulingErrorP99Ms.Should().BeApproximately(driftP99Ns / 1e6, 1e-9);
        result.FloorMs.Should().Be(Math.Max(result.LoopbackJitterMeanMs, result.SchedulingErrorP99Ms), "M-21: floor = max(jitter mean, scheduling p99)");
        if (expectedFloorMs >= 0)
        {
            result.FloorMs.Should().BeApproximately(expectedFloorMs, 1e-9);
        }
        else
        {
            result.FloorMs.Should().Be(result.LoopbackJitterMeanMs, "the RTT swing makes jitter the larger of the two");
            result.LoopbackJitterMeanMs.Should().BeGreaterThan(result.SchedulingErrorP99Ms);
        }

        result.UdpPpsAchieved.Should().Be(1_000);
        result.MaxTcpMbps.Should().BeApproximately(2_300, 1e-6);
        result.Level.Should().Be(Level.Green);
        result.Issues.Should().BeEmpty();
    }

    [Fact]
    [Trait("Category", "Timing")]
    public async Task RunAsync_Cancelled_ReturnsNullStoresNothingWithinOneSecond()
    {
        var harness = new Harness(echoRunner: new FakeTestRunner(TestKind.UdpEcho) { UntilCancelled = true });
        using var stop = new CancellationTokenSource();
        var run = harness.Service.RunAsync("a.lee", stop.Token);
        await Task.Delay(200);

        var watch = System.Diagnostics.Stopwatch.StartNew();
        await stop.CancelAsync();
        var result = await run.WaitAsync(TimeSpan.FromSeconds(5));

        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(1));
        result.Should().BeNull();
        harness.Settings.Values.Should().BeEmpty();
        harness.Activity.Entries.Should().BeEmpty();
        harness.Service.Last.Should().BeNull();
        harness.Service.IsRunning.Should().BeFalse();
        harness.Sessions.Count.Should().Be(0, "every armed self-test session is disarmed");
    }

    [Fact]
    public async Task RunAsync_Completed_StoresThreeSettingsAndOneActivityRow()
    {
        var harness = new Harness();
        var changes = 0;
        harness.Service.Changed += (_, _) => Interlocked.Increment(ref changes);

        var result = await harness.Service.RunAsync("a.lee", CancellationToken.None);

        harness.Settings.Values.Keys.Should().BeEquivalentTo([SettingKeys.SelfTestLastJson, SettingKeys.SelfTestLastAppVersion, SettingKeys.SelfTestLastOsBuild]);
        harness.Settings.Values[SettingKeys.SelfTestLastAppVersion].Should().Be(LocalHelloFactory.AppVersion);
        harness.Settings.Values[SettingKeys.SelfTestLastOsBuild].Should().Be("10.0.26300.0");
        SelfTestService.FromJson(harness.Settings.Values[SettingKeys.SelfTestLastJson]).Should().BeEquivalentTo(result);
        var row = harness.Activity.Entries.Should().ContainSingle().Which;
        row.Kind.Should().Be(ActivityKind.SelfTest);
        row.EventText.Should().Be("Self-test");
        row.StartedByText.Should().Be("a.lee");
        row.OutcomeText.Should().Be("All green");
        row.OutcomeTone.Should().Be(OutcomeTone.Normal);
        harness.Service.Last.Should().Be(result);
        result!.PowerPlan.Should().Be("Balanced");
        result.AutoTuningLevel.Should().Be("normal");
        result.Target.Should().Be("127.0.0.1");
        changes.Should().Be(2, "Changed when it starts and when it ends");
    }

    [Fact]
    public async Task RunAsync_LossAndShortRate_AmberWithIssues()
    {
        var harness = new Harness { Echo = EchoOutputs.Steady(10_000, 1_000, lost: 600) };

        var result = await harness.Service.RunAsync("a.lee", CancellationToken.None);

        result!.Level.Should().Be(Level.Amber);
        result.UdpLost.Should().Be(600);
        result.UdpPpsAchieved.Should().Be(940);
        result.Issues.Should().Equal("Loopback lost 600 of 10,000 probes", "UDP reached 940 of 1,000 pps");
        harness.Activity.Entries.Single().OutcomeTone.Should().Be(OutcomeTone.Warn);
    }

    [Fact]
    public async Task RunIfDue_SameVersionAndOs_DoesNotRun()
    {
        var harness = new Harness();
        harness.Settings.Set(SettingKeys.SelfTestLastJson, "{}");
        harness.Settings.Set(SettingKeys.SelfTestLastAppVersion, LocalHelloFactory.AppVersion);
        harness.Settings.Set(SettingKeys.SelfTestLastOsBuild, "10.0.26300.0");

        await harness.Service.RunIfDueAsync(CancellationToken.None);

        harness.EchoRunner.Calls.Should().Be(0);
    }

    [Fact]
    public async Task RunIfDue_OsBuildChanged_Runs()
    {
        var harness = new Harness();
        harness.Settings.Set(SettingKeys.SelfTestLastJson, "{}");
        harness.Settings.Set(SettingKeys.SelfTestLastAppVersion, LocalHelloFactory.AppVersion);
        harness.Settings.Set(SettingKeys.SelfTestLastOsBuild, "10.0.22631.0");

        await harness.Service.RunIfDueAsync(CancellationToken.None);

        harness.EchoRunner.Calls.Should().Be(1);
        harness.Settings.Values[SettingKeys.SelfTestLastOsBuild].Should().Be("10.0.26300.0");
    }

    [Fact]
    public async Task RunIfDue_AppVersionChanged_Runs()
    {
        var harness = new Harness();
        harness.Settings.Set(SettingKeys.SelfTestLastJson, "{}");
        harness.Settings.Set(SettingKeys.SelfTestLastAppVersion, "0.9.0");
        harness.Settings.Set(SettingKeys.SelfTestLastOsBuild, "10.0.26300.0");

        await harness.Service.RunIfDueAsync(CancellationToken.None);

        harness.EchoRunner.Calls.Should().Be(1);
    }

    [Fact]
    public async Task RunIfDue_NoPreviousResult_Runs()
    {
        var harness = new Harness();

        await harness.Service.RunIfDueAsync(CancellationToken.None);

        harness.EchoRunner.Calls.Should().Be(1);
        harness.Activity.Entries.Should().ContainSingle().Which.StartedByText.Should().Be(SelfTestService.AutoStartedBy);
    }

    [Fact]
    public async Task RunIfDue_UnreadableResult_Runs()
    {
        var harness = new Harness();
        harness.Settings.Set(SettingKeys.SelfTestLastJson, "not json");
        harness.Settings.Set(SettingKeys.SelfTestLastAppVersion, LocalHelloFactory.AppVersion);
        harness.Settings.Set(SettingKeys.SelfTestLastOsBuild, "10.0.26300.0");

        await harness.Service.RunIfDueAsync(CancellationToken.None);

        harness.EchoRunner.Calls.Should().Be(1, "a stored result that cannot be read counts as none");
        harness.Service.Last.Should().NotBeNull();
    }

    [Fact]
    public async Task EngineStart_StoredResult_LoadedAsLastAndChangedRaised()
    {
        var harness = new Harness();
        var stored = await harness.Service.RunAsync("a.lee", CancellationToken.None);
        var reloaded = new Harness();
        reloaded.Settings.Set(SettingKeys.SelfTestLastJson, harness.Settings.Values[SettingKeys.SelfTestLastJson]);
        reloaded.Service.SettleDelay = Timeout.InfiniteTimeSpan;
        var changes = 0;
        reloaded.Service.Changed += (_, _) => Interlocked.Increment(ref changes);

        await ((IEngineComponent)reloaded.Service).StartAsync(CancellationToken.None);

        reloaded.Service.Last.Should().BeEquivalentTo(stored);
        changes.Should().Be(1, "a view that read Last before the engine started learns of the stored result");
    }

    [Fact]
    public async Task RunIfDue_RunActive_DoesNotRun()
    {
        var harness = new Harness();
        harness.Runs.Active.Add(new IdleRunSession());

        await harness.Service.RunIfDueAsync(CancellationToken.None);

        harness.EchoRunner.Calls.Should().Be(0, "never while a run is active");
    }

    [Fact]
    public async Task TcpPart_ArmsOnlyLoopbackOrOwnAddress()
    {
        var any = new EngineOptions();
        var bound = new EngineOptions { InterfaceAddress = "10.20.0.5" };

        SelfTestService.IsSelfTarget(IPAddress.Loopback, any).Should().BeTrue();
        SelfTestService.IsSelfTarget(IPAddress.IPv6Loopback, any).Should().BeTrue();
        SelfTestService.IsSelfTarget(IPAddress.Parse("10.20.0.5"), bound).Should().BeTrue("G13: the bound address is still this PC");
        SelfTestService.IsSelfTarget(IPAddress.Parse("10.20.0.5"), any).Should().BeFalse();
        SelfTestService.IsSelfTarget(IPAddress.Parse("203.0.113.7"), bound).Should().BeFalse("G16: never a real peer");
        SelfTestService.TargetFor(any).Should().Be(IPAddress.Loopback);
        SelfTestService.TargetFor(bound).Should().Be(IPAddress.Parse("10.20.0.5"));
        var anyV6 = new EngineOptions { InterfaceAddress = "::" };
        SelfTestService.TargetFor(anyV6).Should().Be(IPAddress.IPv6Loopback, "\"::\" listens on IPv6 only, and every address is no destination");
        SelfTestService.TargetFor(new EngineOptions { InterfaceAddress = "0.0.0.0" }).Should().Be(IPAddress.Loopback);
        SelfTestService.IsSelfTarget(IPAddress.IPv6Any, anyV6).Should().BeFalse("the unspecified address is never a target");
        SelfTestService.IsSelfTarget(IPAddress.Any, new EngineOptions { InterfaceAddress = "0.0.0.0" }).Should().BeFalse();

        // The armed sessions themselves: the TCP part at 100,000 Mbit/s, from this PC's own address, under the heavy lease.
        var harness = new Harness();
        await harness.Service.RunAsync("a.lee", CancellationToken.None);

        harness.TputResponder.Armed.Should().ContainSingle().Which.Should().Match<ArmedSnapshot>(a =>
            a.Source.Equals(IPAddress.Loopback) && a.RateMbps == 100_000 && a.Streams == 4 && a.LeaseHolder == "self-test");
        harness.EchoResponder.Armed.Should().ContainSingle().Which.Source.Should().Be(IPAddress.Loopback);
        harness.Lease.Holder.Should().BeNull("the lease is released after the TCP part");
    }

    private sealed record ArmedSnapshot(IPAddress Source, int RateMbps, int Streams, string? LeaseHolder);

    private sealed class Harness
    {
        public Harness(ITestRunner? echoRunner = null)
        {
            var time = TimeProvider.System;
            var options = new FixedOptionsMonitor<EngineOptions>(new EngineOptions());
            Sessions = new SessionTable(time, options);
            Lease = new HeavyLease(time);
            EchoRunner = new CountingRunner(echoRunner ?? new ScriptedEchoRunner(this));
            EchoResponder = new RecordingResponder(TestKind.UdpEcho, Lease, () => EchoOutputs.Report(Echo));
            TputResponder = new RecordingResponder(TestKind.TcpThroughput, Lease, () => ResponderReport.Empty(TestKind.TcpThroughput));
            Service = new SelfTestService(
                EchoRunner, EchoResponder, new ScriptedThroughputRunner(), TputResponder, Sessions, Lease, Runs, Settings, Activity,
                new FakeLocalSystemInfo(), new FakeTcpSettingsInfo(), new TimeProviderMonotonicClock(time), time, options,
                NullLogger<SelfTestService>.Instance);
        }

        public UdpEchoRunnerOutput Echo { get; init; } = EchoOutputs.Steady(10_000, 1_000);

        public SessionTable Sessions { get; }

        public HeavyLease Lease { get; }

        public FakeRunCoordinator Runs { get; } = new();

        public InMemorySettingsStore Settings { get; } = new();

        public FakeActivityLog Activity { get; } = new();

        public CountingRunner EchoRunner { get; }

        public RecordingResponder EchoResponder { get; }

        public RecordingResponder TputResponder { get; }

        public SelfTestService Service { get; }
    }

    private sealed class CountingRunner(ITestRunner inner) : ITestRunner
    {
        private int _calls;

        public int Calls => Volatile.Read(ref _calls);

        public TestKind Kind => inner.Kind;

        public Task<TestRunnerOutput> RunAsync(TestSpec granted, ITestSession session, IProgress<RunSample> progress, CancellationToken ct)
        {
            Interlocked.Increment(ref _calls);
            return inner.RunAsync(granted, session, progress, ct);
        }
    }

    private sealed class ScriptedEchoRunner(Harness harness) : ITestRunner
    {
        public TestKind Kind => TestKind.UdpEcho;

        public Task<TestRunnerOutput> RunAsync(TestSpec granted, ITestSession session, IProgress<RunSample> progress, CancellationToken ct) =>
            Task.FromResult<TestRunnerOutput>(harness.Echo);
    }

    /// <summary>2,300 Mbit/s after the omit second: 1,437,500,000 B over 5 s.</summary>
    private sealed class ScriptedThroughputRunner : ITestRunner
    {
        public TestKind Kind => TestKind.TcpThroughput;

        public Task<TestRunnerOutput> RunAsync(TestSpec granted, ITestSession session, IProgress<RunSample> progress, CancellationToken ct)
        {
            var spec = (TcpThroughputSpec)granted;
            return Task.FromResult<TestRunnerOutput>(new TcpThroughputRunnerOutput(
                spec, [], 1_437_500_000, 5_000_000_000, [], true, "normal", TestTimes.Start, TestTimes.Start.AddSeconds(6)));
        }
    }

    private sealed class RecordingResponder(TestKind kind, HeavyLease lease, Func<ResponderReport> report) : ITestResponder
    {
        public TestKind Kind => kind;

        public ConcurrentQueue<ArmedSnapshot> Armed { get; } = new();

        public Task<ResponderReport> ServeAsync(TestSpec granted, IResponderSession session, CancellationToken ct)
        {
            var throughput = granted as TcpThroughputSpec;
            Armed.Enqueue(new ArmedSnapshot(session.Armed.SourceAddress, throughput?.RateMbps ?? 0, throughput?.Streams ?? 0, lease.Holder?.UserName));
            return Task.FromResult(report());
        }
    }

    private sealed class IdleRunSession : IRunSession
    {
        public event EventHandler<RunUpdatedEventArgs>? Updated
        {
            add { }
            remove { }
        }

        public RunId Id { get; } = RunId.New();

        public RunSnapshot Current => throw new NotSupportedException();

        public Task<Run> Completion => new TaskCompletionSource<Run>().Task;

        public Task StopAsync(string stoppedBy, CancellationToken ct) => Task.CompletedTask;
    }
}

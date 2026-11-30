using System.Globalization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NetworkTester.Domain.Clock;
using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Clock;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Persistence;
using NetworkTester.Engine.Tests.Support.Fakes;
using NetworkTester.Engine.Tests.Support.Timing;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Clock;

public sealed class ClockCheckServiceTests
{
    private static readonly DeviceId s_branch = new(Guid.Parse("FFFFFFFF-0000-0000-0000-000000000002"));
    private static readonly DeviceId s_drSite = new(Guid.Parse("FFFFFFFF-0000-0000-0000-000000000003"));

    [Fact]
    public async Task ClockCheckService_FirstStart_ChecksOnceAndStores()
    {
        await using var fixture = await Fixture.StartAsync();

        await fixture.ChecksAsync(1);

        fixture.Store.Checks.Should().ContainSingle().Which.Should().Be(new SntpMeasurement("time.example.lan", 0.3, 0.5, TestTimes.Start));
        fixture.Service.Current.Kind.Should().Be(ClockStatusKind.Synced);
        fixture.Service.Current.DisplayText.Should().Be("Synced ±0.5 ms");
        fixture.Service.Current.OwnCheck.Should().NotBeNull();
        fixture.Service.Details.CheckedUtc.Should().Be(TestTimes.Start);
    }

    [Fact]
    public async Task ClockCheckService_Every15Minutes_ChecksAgain()
    {
        await using var fixture = await Fixture.StartAsync();
        await fixture.ChecksAsync(1);

        await fixture.AdvanceUntilAsync(() => fixture.Sntp.Count >= 2, TimeSpan.FromMinutes(1));

        var times = fixture.Sntp.Times.ToArray();
        (times[1] - times[0]).Should().BeGreaterThanOrEqualTo(TimeSpan.FromMinutes(15)).And.BeLessThan(TimeSpan.FromMinutes(17));
    }

    [Fact]
    public async Task ClockCheckService_CheckNow_ReturnsFreshDetails()
    {
        await using var fixture = await Fixture.StartAsync();
        await fixture.ChecksAsync(1);
        fixture.Time.Advance(TimeSpan.FromMilliseconds(400));
        fixture.Sntp.Next = FakeSntpQuery.Good(1.2, 0.8);

        var details = await AsyncAssert.CompletesAsync(fixture.Service.CheckNowAsync(CancellationToken.None));

        details.CheckedUtc.Should().Be(fixture.Time.GetUtcNow());
        details.OwnCheck!.OffsetMs.Should().Be(1.2);
        details.Status.DisplayText.Should().Be("Synced ±0.8 ms");
        details.TimeServer.Should().Be("time.example.lan");
        details.TimeServerFromWindows.Should().BeTrue();
        details.CrossCheck.Text.Should().Be("No reachable devices to compare with yet");
    }

    [Fact]
    public async Task ClockCheckService_OverrideServer_IsUsed_AndTextSaysNotFromWindows()
    {
        await using var fixture = await Fixture.StartAsync(settings => settings.Set(SettingKeys.ClockTimeServerOverride, " ntp.example.lan "));

        await fixture.ChecksAsync(1);

        fixture.Sntp.Servers.Should().Equal("ntp.example.lan");
        fixture.Service.Details.TimeServer.Should().Be("ntp.example.lan");
        fixture.Service.Details.TimeServerFromWindows.Should().BeFalse();
    }

    [Fact]
    public async Task ClockCheckService_Unreachable_IsUnverifiedNamingTheServer()
    {
        await using var fixture = await Fixture.StartAsync(sntp: (server, _) => SntpQueryResult.Failed($"Could not reach {server} (UDP 123)."));

        await fixture.ChecksAsync(1);

        fixture.Service.Current.Kind.Should().Be(ClockStatusKind.Unverified);
        fixture.Service.Current.Reason.Should().Be("Windows says the clock is synced, but the app could not reach time.example.lan to check.");
        fixture.Service.Details.OwnCheckFailureText.Should().Be("Could not reach time.example.lan (UDP 123).");
        fixture.Store.Checks.Should().BeEmpty("only good checks are stored");
    }

    [Fact]
    public async Task ClockCheckService_TimeStep_RaisesEventAndGoesRedUntilNextGoodCheck()
    {
        await using var fixture = await Fixture.StartAsync();
        await fixture.ChecksAsync(1);
        var stepped = new TaskCompletionSource<TimeStep>(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Service.TimeStepped += (_, e) => stepped.TrySetResult(e.Step);

        // The loop observes once on real (fake) time, then the wall clock jumps 2 s while the monotonic clock does not.
        await fixture.AdvanceUntilAsync(() => fixture.Observed, TimeSpan.FromSeconds(1));
        fixture.Clock.StepWall(TimeSpan.FromSeconds(2));
        await fixture.AdvanceUntilAsync(() => stepped.Task.IsCompleted, TimeSpan.FromMilliseconds(500));
        var step = await AsyncAssert.CompletesAsync(stepped.Task);

        step.StepMs.Should().BeApproximately(2_000, 1);
        fixture.Service.Current.Kind.Should().Be(ClockStatusKind.OutOfSync);
        fixture.Service.Current.Reason.Should().Be("The clock stepped by 2.0 s at " + step.AtUtc.ToString("HH:mm", CultureInfo.InvariantCulture) + ".");

        // One check 5 s after the step (§ 8 Q4); a good one later than the step clears it.
        await fixture.AdvanceUntilAsync(() => fixture.Sntp.Count >= 2, TimeSpan.FromSeconds(1));
        (fixture.Sntp.Times.Last() - step.AtUtc).Should().BeLessThan(TimeSpan.FromSeconds(8));
        await AsyncAssert.CompletesAsync(fixture.WaitForKindAsync(ClockStatusKind.Synced));
    }

    [Fact]
    public async Task ClockCheckService_PeerEvidenceBlamesPeer_StatusForPeerIsRed()
    {
        await using var fixture = await Fixture.StartAsync();
        await fixture.ChecksAsync(1);
        var now = fixture.Time.GetUtcNow();
        var service = fixture.Service;

        service.ReportPeerOwnCheck(s_branch, "Branch-02", new SntpMeasurement("Branch-02", -0.2, 0.4, now));
        service.ReportPeerOwnCheck(s_drSite, "DR-Site", new SntpMeasurement("DR-Site", 0.1, 0.4, now));
        service.ReportPeerEvidence(s_drSite, new PeerClockEvidence(s_drSite, "DR-Site", new PeerOffsetEstimate(0.2, 0.2, 0, 50), null, now));
        var changes = 0;
        service.Changed += (_, _) => Interlocked.Increment(ref changes);
        service.ReportPeerEvidence(s_branch, new PeerClockEvidence(s_branch, "Branch-02", new PeerOffsetEstimate(40.5, 0.2, 0, 50), null, now));

        Volatile.Read(ref changes).Should().BePositive("blaming a peer changes its Clock cell although this device's status stays the same");
        var reported = new ClockStatus(ClockStatusKind.Synced, 0.4, null);
        var branch = service.StatusForPeer(s_branch, reported);
        branch.Kind.Should().Be(ClockStatusKind.OutOfSync);
        branch.Reason.Should().Be("Clock at Branch-02 is wrong by about 40 ms");
        service.StatusForPeer(s_drSite, reported).Should().Be(reported);
        service.Current.Kind.Should().Be(ClockStatusKind.Synced, "the local clock agrees with DR-Site");
        service.Details.CrossCheck.Text.Should().Be("Consistent with 1 of 2 reachable devices");
    }

    [Fact]
    public async Task ClockCheckService_NewGoodCheckWithSameStatus_RaisesChanged()
    {
        await using var fixture = await Fixture.StartAsync();
        await fixture.ChecksAsync(1);
        var changes = 0;
        fixture.Service.Changed += (_, _) => Interlocked.Increment(ref changes);

        // Two stable Synced checks 15 min apart: the second must still reach the peers (their copy goes stale at 30 min).
        await fixture.AdvanceUntilAsync(() => Volatile.Read(ref changes) > 0, TimeSpan.FromMinutes(1));

        fixture.Sntp.Count.Should().BeGreaterThanOrEqualTo(2);
        fixture.Service.Current.DisplayText.Should().Be("Synced ±0.5 ms");
        fixture.Service.Current.OwnCheck!.AtUtc.Should().BeAfter(TestTimes.Start);
    }

    [Fact]
    public async Task ClockCheckService_FreshStoredCheck_ShowsWhileFirstQueryIsOut()
    {
        var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var fixture = await Fixture.StartAsync(
            stored: time => new SntpMeasurement("time.example.lan", 0.2, 0.7, time.GetUtcNow() - TimeSpan.FromMinutes(5)),
            holdQueries: hold.Task);

        await AsyncAssert.CompletesAsync(fixture.WaitForKindAsync(ClockStatusKind.Synced));

        fixture.Service.Current.DisplayText.Should().Be("Synced ±0.7 ms");
        fixture.Sntp.Count.Should().Be(0, "the first query is still out");
        hold.SetResult();
    }

    [Fact]
    public async Task ClockCheckService_CheckThrows_LoopSurvivesAndReportsFailure()
    {
        await using var fixture = await Fixture.StartAsync(sntpThrows: new InvalidOperationException("boom"));
        await fixture.ChecksAsync(1);
        await AsyncAssert.CompletesAsync(fixture.WaitForKindAsync(ClockStatusKind.Unverified));
        fixture.Service.Details.OwnCheckFailureText.Should().Be("The clock check failed (InvalidOperationException).");

        fixture.Sntp.Throw = null;
        await fixture.AdvanceUntilAsync(() => fixture.Sntp.Count >= 2, TimeSpan.FromMinutes(1));

        await AsyncAssert.CompletesAsync(fixture.WaitForKindAsync(ClockStatusKind.Synced));
    }

    [Fact]
    [Trait("Category", "Timing")]
    public async Task ClockCheckService_Stop_EndsTheLoopWithinOneSecond()
    {
        await using var fixture = await Fixture.StartAsync();
        await fixture.ChecksAsync(1);

        var watch = System.Diagnostics.Stopwatch.StartNew();
        await fixture.Service.StopAsync(EngineStopReason.AppClosing, CancellationToken.None);

        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(1));
    }

    private sealed class Fixture : IAsyncDisposable
    {
        private Fixture(FakeTimeProvider time)
        {
            Time = time;
            Clock = new SteppableClock(time);
            Sntp = new RecordingSntp(time);
            Store = new InMemoryClockCheckStore();
            Settings = new InMemorySettingsStore();
            Devices = new FakeDeviceStore();
            Service = new ClockCheckService(
                time, new ObservingClock(this), new FakeTimeSyncStatusSource(time), Sntp, Store, Settings, Devices, NullLogger<ClockCheckService>.Instance);
        }

        public FakeTimeProvider Time { get; }

        public SteppableClock Clock { get; }

        public RecordingSntp Sntp { get; }

        public InMemoryClockCheckStore Store { get; }

        public InMemorySettingsStore Settings { get; }

        public FakeDeviceStore Devices { get; }

        public ClockCheckService Service { get; }

        /// <summary>True once the loop has read the monotonic clock after its first check (it is parked in its 1 s wait).</summary>
        public bool Observed { get; private set; }

        public static async Task<Fixture> StartAsync(
            Action<InMemorySettingsStore>? settings = null,
            Func<string, DateTimeOffset, SntpQueryResult>? sntp = null,
            Exception? sntpThrows = null,
            Func<FakeTimeProvider, SntpMeasurement>? stored = null,
            Task? holdQueries = null)
        {
            var fixture = new Fixture(TestTimes.NewFakeTime());
            fixture.Sntp.Next = sntp ?? FakeSntpQuery.Good(0.3, 0.5);
            fixture.Sntp.Throw = sntpThrows;
            fixture.Sntp.Hold = holdQueries;
            if (stored is not null)
            {
                await fixture.Store.AppendAsync(stored(fixture.Time), CancellationToken.None);
            }

            settings?.Invoke(fixture.Settings);
            await fixture.Devices.SaveLocalAsync(
                new LocalDevice(new DeviceId(Guid.Parse("00000000-0000-0000-0000-000000000001")), "HQ", "hq.example.lan", "10.20.0.4", null, 47200, 47201),
                CancellationToken.None);
            await fixture.Service.StartAsync(CancellationToken.None);
            return fixture;
        }

        public Task ChecksAsync(int count) => EventuallyAsync(() => Sntp.Count >= count && Service.Details.CheckedUtc is not null);

        /// <summary>Moves fake time on by <paramref name="step"/> until <paramref name="done"/>; gives the loop real time to run between steps.</summary>
        public async Task AdvanceUntilAsync(Func<bool> done, TimeSpan step)
        {
            var deadline = DateTime.UtcNow + AsyncAssert.DefaultTimeout;
            while (!done())
            {
                DateTime.UtcNow.Should().BeBefore(deadline, "the condition should hold after a few fake steps");
                Time.Advance(step);
                await Task.Delay(5);
            }
        }

        public Task WaitForKindAsync(ClockStatusKind kind) => EventuallyAsync(() => Service.Current.Kind == kind);

        public async ValueTask DisposeAsync()
        {
            await Service.StopAsync(EngineStopReason.AppClosing, CancellationToken.None);
            Service.Dispose();
        }

        private static async Task EventuallyAsync(Func<bool> done)
        {
            var deadline = DateTime.UtcNow + AsyncAssert.DefaultTimeout;
            while (!done())
            {
                DateTime.UtcNow.Should().BeBefore(deadline);
                await Task.Delay(5);
            }
        }

        /// <summary>The fixture's steppable clock, noting when the loop first reads it after a check.</summary>
        private sealed class ObservingClock(Fixture fixture) : NetworkTester.Engine.Timing.IMonotonicClock
        {
            public long NowNs()
            {
                if (fixture.Sntp.Count > 0)
                {
                    fixture.Observed = true;
                }

                return fixture.Clock.NowNs();
            }
        }
    }

    /// <summary>A <see cref="FakeSntpQuery"/> that also records the fake time of every query.</summary>
    private sealed class RecordingSntp(FakeTimeProvider time) : ISntpQuery
    {
        private readonly FakeSntpQuery _inner = new(time);

        public System.Collections.Concurrent.ConcurrentQueue<DateTimeOffset> Times { get; } = new();

        public IEnumerable<string> Servers => _inner.Servers;

        public int Count => _inner.Count;

        public Func<string, DateTimeOffset, SntpQueryResult> Next
        {
            get => _inner.Next;
            set => _inner.Next = value;
        }

        public Exception? Throw
        {
            get => _inner.Throw;
            set => _inner.Throw = value;
        }

        /// <summary>While set and not complete, every query waits for it (the first check still out).</summary>
        public Task? Hold { get; set; }

        public async Task<SntpQueryResult> QueryAsync(string server, CancellationToken ct)
        {
            Times.Enqueue(time.GetUtcNow());
            if (Hold is { } hold)
            {
                await hold.WaitAsync(ct);
            }

            return await _inner.QueryAsync(server, ct);
        }
    }
}

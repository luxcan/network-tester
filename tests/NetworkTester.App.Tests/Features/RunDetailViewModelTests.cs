using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using NetworkTester.App.Features.RunDetail;
using NetworkTester.App.Infrastructure;
using NetworkTester.App.Navigation;
using NetworkTester.App.Shell;
using NetworkTester.App.Tests.Support;
using NetworkTester.Domain.Badges;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Statistics;
using NetworkTester.Engine.Runs;
using NetworkTester.Engine.Tests.Support.Fakes;
using NetworkTester.Tests.Shared;

namespace NetworkTester.App.Tests.Features;

/// <summary>Run detail (RunDetail.dc.html, PRP 18 § 6): one layout for a live and a stored run, U-9 states, G1 / G12 / Stop / notes.</summary>
public sealed class RunDetailViewModelTests
{
    private static readonly DeviceId s_peer = new(Guid.NewGuid());

    [Fact]
    public async Task Load_ActiveRun_ShowsLiveRunningState()
    {
        await using var rig = await RunDetailRig.CreateAsync();
        var session = rig.AddActive(SnapshotBuilder.CommissionRunning(s_peer));

        await rig.Screen.LoadAsync(new NavTarget.RunDetail(session.Id), CancellationToken.None);

        rig.Screen.TitleText.Should().Be("Commission link · HQ ↔ Branch-02");
        rig.Screen.StateText.Should().Be("Running");
        rig.Screen.State.Should().Be(RunState.Running);
        rig.Screen.SetupText.Should().Be("latency 1 min · 400 Mbit/s (50 %) · 10 s each way · started by a.lee on HQ");
        rig.Screen.ClockText.Should().Be("1:18 of about 1:45");
        rig.Screen.ProgressPercent.Should().BeApproximately(74.3, 0.1);
        rig.Screen.IsLive.Should().BeTrue();
        rig.Screen.IsRunning.Should().BeTrue();
        rig.Screen.IsEnded.Should().BeFalse("Your notes, Copy summary, Export CSV and Run again wait for the end");
        rig.Screen.Phases.Should().HaveCount(8);
        rig.Screen.Phases[4].Should().Be(new PhaseRowViewModel("HQ → Branch-02", "6 of 10 s", PhaseState.Current));
        rig.Screen.Phases.Skip(5).Should().OnlyContain(p => p.State == PhaseState.Waiting);
        rig.Screen.Findings.Select(f => f.Level).Should().Equal(Level.Green, Level.Green, Level.Amber);
        rig.Screen.NotTestedLine.Should().Be("Not tested: QoS classes, other times of day (see monitoring).");
        rig.Screen.StopCommand.CanExecute(null).Should().BeTrue();
        rig.Screen.ThroughputNowText.Should().Be("now: HQ → Branch-02 400 Mbit/s");
        rig.Screen.ErrorText.Should().BeNull();
    }

    [Fact]
    public async Task Load_StoredCompleted_ShowsEndedLayout()
    {
        await using var rig = await RunDetailRig.CreateAsync();
        var stored = rig.AddStored(SnapshotBuilder.CommissionCompleted(s_peer));

        await rig.Screen.LoadAsync(new NavTarget.RunDetail(stored.Id), CancellationToken.None);

        rig.Screen.StateText.Should().Be("Completed");
        rig.Screen.ClockText.Should().Be("finished 09:14");
        rig.Screen.ProgressPercent.Should().Be(100);
        rig.Screen.IsLive.Should().BeFalse();
        rig.Screen.IsEnded.Should().BeTrue();
        rig.Screen.StopCommand.CanExecute(null).Should().BeFalse();
        rig.Screen.ShowsCopySummary.Should().BeTrue("PRP 19 wired the shared Copy summary");
        rig.Screen.ShowsExportCsv.Should().BeTrue("and Export CSV");
        rig.Screen.Label.Should().Be("Before QoS change");
        rig.Screen.Notes.Should().Be("Baseline before the carrier enables QoS on 2 Dec.");
        rig.Screen.ThroughputNowText.Should().Be("result: 399 / 398 Mbit/s");
        rig.Screen.Streams.Should().HaveCount(4);
        rig.Screen.Streams[0].Should().Be(new StreamRowViewModel("1", "101 Mbit/s", "0.01 %", "18 ms", "100 Mbit/s", "0.01 %", "18 ms"));
        rig.Screen.RttPercentilesText.Should().Be("12.4 / 14.1 / 18.9 ms");
        rig.Screen.LossGapText.Should().Be("1 of 2,900 · 20 ms");
        rig.Screen.JitterText.Should().Be("0.9 / 2.4 ms");
        rig.Screen.LargePacketsHeading.Should().Be("Large packets (1,300 B)");
        rig.Screen.LargePacketsText.Should().Be("0 of 290 lost");
        rig.Screen.LargePacketsLevel.Should().Be(Level.Green);
        rig.Screen.ForwardLegend.Should().Be("HQ → Branch-02");
        rig.Screen.ReverseLegend.Should().Be("Branch-02 → HQ");
        rig.Screen.RateLegend.Should().Be("rate 400 Mbit/s");
        rig.Screen.LocalHostHeader.Should().Be("HQ (this device)");
        rig.Screen.PeerHostHeader.Should().Be("Branch-02");
        rig.Screen.HostRows.Should().HaveCount(7);

    }

    [Fact]
    public async Task RunDetailViewModel_CopySummaryAndExport_UseTheSharedServices()
    {
        await using var rig = await RunDetailRig.CreateAsync();
        var stored = rig.AddStored(SnapshotBuilder.CommissionCompleted(s_peer));
        await rig.Store.CreateAsync(SnapshotBuilder.StoredRun(stored, rig.Link), CancellationToken.None);
        await rig.Shell.Devices.UpsertPeerAsync(FakePeerDirectory.NewPeer("Branch-02") with { Id = s_peer }, CancellationToken.None);
        var folder = Path.Combine(rig.Shell.Sandbox.Root, "exports");
        Directory.CreateDirectory(folder);
        rig.Shell.FolderPicker.Answer = folder;
        await rig.Screen.LoadAsync(new NavTarget.RunDetail(stored.Id), CancellationToken.None);

        await rig.Screen.CopySummaryCommand!.ExecuteAsync(null);

        rig.Shell.Clipboard.Texts.Should().ContainSingle().Which.Should().StartWith("Network Tester · Commission link · HQ ↔ Branch-02");
        rig.Screen.Feedback.Text.Should().Be("Summary copied to the clipboard.");

        await rig.Screen.ExportCsvCommand!.ExecuteAsync(null);

        rig.Shell.Exporter.Calls.Should().ContainSingle().Which.Should().Be(("run", folder, (object)stored.Id));
        rig.Screen.Feedback.Text.Should().Be("Exported 36,000 rows to " + Path.Combine(folder, "run.csv"));
    }

    [Fact]
    public async Task Load_StoppedPartial_ShowsStoppedAndNotRun()
    {
        await using var rig = await RunDetailRig.CreateAsync();
        var stored = rig.AddStored(SnapshotBuilder.CommissionStopped(s_peer));

        await rig.Screen.LoadAsync(new NavTarget.RunDetail(stored.Id), CancellationToken.None);

        rig.Screen.StateText.Should().Be("Stopped by a.lee · partial");
        rig.Screen.State.Should().Be(RunState.Stopped, "the progress bar and dot take Warn (RunStateToBrushConverter)");
        rig.Screen.Phases[4].Should().Be(new PhaseRowViewModel("HQ → Branch-02", "stopped", PhaseState.Stopped));
        rig.Screen.Phases.Skip(5).Should().OnlyContain(p => p.ValueText == "not run" && p.State == PhaseState.NotRun);
        rig.Screen.IsEnded.Should().BeTrue();
    }

    [Fact]
    public async Task Load_Failed_ShowsReason()
    {
        await using var rig = await RunDetailRig.CreateAsync();
        var stored = rig.AddStored(SnapshotBuilder.Failed(s_peer));

        await rig.Screen.LoadAsync(new NavTarget.RunDetail(stored.Id), CancellationToken.None);

        rig.Screen.StateText.Should().Be("Failed: app closed at Branch-02");
        rig.Screen.State.Should().Be(RunState.Failed);
    }

    [Fact]
    public async Task Load_UnknownRun_ShowsError()
    {
        await using var rig = await RunDetailRig.CreateAsync();

        await rig.Screen.LoadAsync(new NavTarget.RunDetail(RunId.New()), CancellationToken.None);

        rig.Screen.ErrorText.Should().StartWith("Could not open the run: ");
        rig.Screen.HasRun.Should().BeFalse();
    }

    [Theory]
    [InlineData(ProfileKind.QuickCheck, true, false)]
    [InlineData(ProfileKind.Latency, true, false)]
    [InlineData(ProfileKind.Throughput, false, true)]
    [InlineData(ProfileKind.CommissionLink, true, true)]
    public async Task Profile_DeterminesCharts_Theory(ProfileKind profile, bool latency, bool throughput)
    {
        await using var rig = await RunDetailRig.CreateAsync();
        var stored = rig.AddStored(SnapshotBuilder.ForProfile(s_peer, profile, running: false));

        await rig.Screen.LoadAsync(new NavTarget.RunDetail(stored.Id), CancellationToken.None);

        rig.Screen.ShowsLatency.Should().Be(latency);
        rig.Screen.ShowsThroughput.Should().Be(throughput);
        (rig.Screen.Rtt is not null).Should().Be(latency);
        (rig.Screen.Throughput is not null).Should().Be(throughput);
        rig.Screen.HostRows.Should().HaveCount(7, "the host card shows for every profile");
    }

    [Fact]
    public async Task Clock_LatencyAndThroughput_HaveNoAbout()
    {
        await using var rig = await RunDetailRig.CreateAsync();
        var session = rig.AddActive(SnapshotBuilder.ForProfile(s_peer, ProfileKind.Throughput, running: true));

        await rig.Screen.LoadAsync(new NavTarget.RunDetail(session.Id), CancellationToken.None);

        rig.Screen.ClockText.Should().Be("0:09 of 0:24", "§ 8 Q12: Latency and Throughput totals are exact");
    }

    [Fact]
    public async Task Updated_ManyEventsOnEngineThread_AppliesLatestOncePerPost()
    {
        var ui = new QueuedUiDispatcher();
        await using var rig = await RunDetailRig.CreateAsync(ui);
        var session = rig.AddActive(SnapshotBuilder.CommissionRunning(s_peer));
        await rig.Screen.LoadAsync(new NavTarget.RunDetail(session.Id), CancellationToken.None);
        var clocks = new List<string>();
        rig.Screen.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(RunDetailViewModel.ClockText))
            {
                clocks.Add(rig.Screen.ClockText);
            }
        };

        await Task.Run(() =>
        {
            for (var i = 1; i <= 50; i++)
            {
                session.Publish(session.Current with { Elapsed = TimeSpan.FromSeconds(78 + i) });
            }
        });

        ui.PendingCount.Should().Be(1, "G1: one apply is posted while another is pending");
        rig.Screen.ClockText.Should().Be("1:18 of about 1:45", "nothing changes before the UI thread runs");
        ui.RunPending();
        clocks.Should().Equal("2:08 of about 1:45");
    }

    [Fact]
    public async Task Stop_CallsSessionStopWithUserName()
    {
        await using var rig = await RunDetailRig.CreateAsync();
        var session = rig.AddActive(SnapshotBuilder.CommissionRunning(s_peer));
        session.StopGate = new TaskCompletionSource();
        await rig.Screen.LoadAsync(new NavTarget.RunDetail(session.Id), CancellationToken.None);

        var stop = rig.Screen.StopCommand.ExecuteAsync(null);

        session.Stops.Should().Equal("a.lee");
        rig.Screen.StopCommand.CanExecute(null).Should().BeFalse("the button is off while the stop runs");
        session.StopGate.SetResult();
        await stop;
        rig.Screen.ErrorText.Should().BeNull();
    }

    [Fact]
    public async Task Completion_ReloadsStoredSnapshot()
    {
        await using var rig = await RunDetailRig.CreateAsync();
        var running = SnapshotBuilder.CommissionRunning(s_peer);
        var session = rig.AddActive(running);
        await rig.Screen.LoadAsync(new NavTarget.RunDetail(session.Id), CancellationToken.None);
        rig.Queries.Snapshots[session.Id] = SnapshotBuilder.CommissionStopped(s_peer) with { Id = session.Id };
        var ended = WhenAsync(rig.Screen, nameof(RunDetailViewModel.IsRunning), () => !rig.Screen.IsRunning);

        session.End(SnapshotBuilder.StoredRun(running, rig.Link));

        await AsyncAssert.CompletesAsync(ended);
        rig.Queries.Loads.Should().Contain(session.Id);
        rig.Screen.IsLive.Should().BeFalse();
        rig.Screen.StateText.Should().Be("Stopped by a.lee · partial");
        session.SubscriberCount.Should().Be(0);
    }

    [Fact]
    public async Task Completion_Faulted_StillReloads()
    {
        await using var rig = await RunDetailRig.CreateAsync();
        var session = rig.AddActive(SnapshotBuilder.CommissionRunning(s_peer));
        await rig.Screen.LoadAsync(new NavTarget.RunDetail(session.Id), CancellationToken.None);
        rig.Queries.Snapshots[session.Id] = SnapshotBuilder.Failed(s_peer) with { Id = session.Id };
        var ended = WhenAsync(rig.Screen, nameof(RunDetailViewModel.IsRunning), () => !rig.Screen.IsRunning);

        session.Fail(new IOException("The responder closed the connection."));

        await AsyncAssert.CompletesAsync(ended);
        rig.Screen.StateText.Should().Be("Failed: app closed at Branch-02");
    }

    [Fact]
    public async Task Unload_DoesNotStopRun_AndUnsubscribes()
    {
        await using var rig = await RunDetailRig.CreateAsync();
        var session = rig.AddActive(SnapshotBuilder.CommissionRunning(s_peer));
        await rig.Screen.LoadAsync(new NavTarget.RunDetail(session.Id), CancellationToken.None);

        rig.Screen.Unload();
        session.Publish(session.Current with { Elapsed = TimeSpan.FromSeconds(99) });

        session.Stops.Should().BeEmpty("leaving Run detail never stops the run");
        session.SubscriberCount.Should().Be(0);
        rig.Screen.ClockText.Should().Be("1:18 of about 1:45");
    }

    [Fact]
    public async Task SaveNotes_SavesOnlyLabelAndNotes()
    {
        await using var rig = await RunDetailRig.CreateAsync();
        var snapshot = rig.AddStored(SnapshotBuilder.CommissionCompleted(s_peer) with { Label = null, Notes = null });
        var run = SnapshotBuilder.StoredRun(snapshot, rig.Link);
        await rig.Store.CreateAsync(run, CancellationToken.None);
        await rig.Screen.LoadAsync(new NavTarget.RunDetail(snapshot.Id), CancellationToken.None);

        rig.Screen.Label = "Before QoS change";
        rig.Screen.Notes = "Baseline before the carrier enables QoS on 2 Dec.";
        await rig.Screen.SaveNotesCommand.ExecuteAsync(null);

        var saved = (await rig.Store.GetAsync(snapshot.Id, CancellationToken.None))!;
        saved.Label.Should().Be("Before QoS change");
        saved.Notes.Should().Be("Baseline before the carrier enables QoS on 2 Dec.");
        saved.Should().BeEquivalentTo(run with { Label = saved.Label, Notes = saved.Notes }, "only the label and the notes change");
        rig.Screen.ErrorText.Should().BeNull();
    }

    [Fact]
    public async Task RunAgain_NavigatesWithRequest()
    {
        var runTest = new TestModal();
        await using var rig = await RunDetailRig.CreateAsync(configure: services =>
            services.AddKeyedSingleton<ViewModelBase>(typeof(NavTarget.RunTest), (_, _) => runTest));
        var stored = rig.AddStored(SnapshotBuilder.CommissionCompleted(s_peer));
        await rig.Screen.LoadAsync(new NavTarget.RunDetail(stored.Id), CancellationToken.None);

        var open = rig.Screen.RunAgainCommand.ExecuteAsync(null);

        runTest.LastTarget.Should().Be(new NavTarget.RunTest(s_peer, ProfileKind.CommissionLink, stored.Request));
        runTest.Cancel();
        await open;
    }

    [Fact]
    public async Task Breadcrumb_ThreeParts()
    {
        await using var rig = await RunDetailRig.CreateAsync();
        var stored = rig.AddStored(SnapshotBuilder.CommissionCompleted(s_peer));

        await rig.Screen.LoadAsync(new NavTarget.RunDetail(stored.Id), CancellationToken.None);

        rig.Screen.Breadcrumb.Should().Equal(
            new BreadcrumbPart("Devices", new NavTarget.Devices()),
            new BreadcrumbPart("Branch-02", new NavTarget.LinkDetail(s_peer)),
            new BreadcrumbPart("Commission link · today 09:12", null));
    }

    [Fact]
    public async Task StatsRow_GatedPercentile_ShowsDash()
    {
        await using var rig = await RunDetailRig.CreateAsync();
        var completed = SnapshotBuilder.CommissionCompleted(s_peer);
        var stored = rig.AddStored(completed with { Summary = completed.Summary with { Latency = SnapshotBuilder.Latency(PercentileValue.TooFew) } });

        await rig.Screen.LoadAsync(new NavTarget.RunDetail(stored.Id), CancellationToken.None);

        rig.Screen.RttPercentilesText.Should().Be("12.4 / 14.1 / — ms");
    }

    [Fact]
    public async Task StatsRow_NoLatencySummaryYet_ShowsDashes()
    {
        await using var rig = await RunDetailRig.CreateAsync();
        var session = rig.AddActive(SnapshotBuilder.ForProfile(s_peer, ProfileKind.Latency, running: true));

        await rig.Screen.LoadAsync(new NavTarget.RunDetail(session.Id), CancellationToken.None);

        rig.Screen.RttPercentilesText.Should().Be("—");
        rig.Screen.LossGapText.Should().Be("—");
        rig.Screen.LargePacketsLevel.Should().BeNull();
    }

    private static Task WhenAsync(INotifyPropertyChanged source, string property, Func<bool> condition)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        source.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == property && condition())
            {
                done.TrySetResult();
            }
        };
        return done.Task;
    }

    private sealed class RunDetailRig : IAsyncDisposable
    {
        private RunDetailRig(ShellHarness shell, IUiDispatcher? ui)
        {
            Shell = shell;
            Screen = shell.NewRunDetail(Store, ui);
        }

        public ShellHarness Shell { get; }

        public FakeRunQueries Queries => Shell.RunQueries;

        public InMemoryRunStore Store { get; } = new();

        public LinkSettings Link { get; } = LinkSettings.DefaultFor(s_peer) with { LinkSpeedMbps = 800 };

        public RunDetailViewModel Screen { get; }

        public static async Task<RunDetailRig> CreateAsync(IUiDispatcher? ui = null,
            Action<IServiceCollection>? configure = null) =>
            new(await ShellHarness.CreateAsync(configure), ui);

        public FakeRunSession AddActive(RunSnapshot snapshot)
        {
            var session = new FakeRunSession(snapshot);
            Shell.Runs.Active.Add(session);
            return session;
        }

        public RunSnapshot AddStored(RunSnapshot snapshot)
        {
            Queries.Snapshots[snapshot.Id] = snapshot;
            return snapshot;
        }

        public ValueTask DisposeAsync()
        {
            Screen.Unload();
            return Shell.DisposeAsync();
        }
    }
}

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NetworkTester.App.Features.RunTest;
using NetworkTester.App.Navigation;
using NetworkTester.App.Shell;
using NetworkTester.App.Tests.Support;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Limits;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Control;
using NetworkTester.Engine.Peers;
using NetworkTester.Engine.Runs;
using NetworkTester.Engine.Sessions;
using NetworkTester.Engine.Tests.Support.Fakes;
using NetworkTester.Tests.Shared;

namespace NetworkTester.App.Tests.Features;

/// <summary>The Run test modal (TestModal.dc.html, PRP 18 § 6): every text comes from RunTestValidator / LoadBoxBuilder / ProfilePlanner.</summary>
public sealed class RunTestViewModelTests
{
    [Fact]
    public async Task Load_NoProfileGiven_OpensOnQuickCheck()
    {
        await using var rig = await RunTestRig.CreateAsync();

        rig.Modal.SelectedProfile.Should().Be(ProfileKind.QuickCheck);
        rig.Modal.Profiles.Single(p => p.IsSelected).Profile.Should().Be(ProfileKind.QuickCheck);
        rig.Modal.ShowsLatencyDuration.Should().BeFalse();
        rig.Modal.ShowsHeavyFields.Should().BeFalse();
        rig.Modal.LoadBox.Should().BeNull();
        rig.Modal.StartCommand.CanExecute(null).Should().BeTrue("Quick check needs no confirmation");
    }

    [Fact]
    public async Task Load_LastLightProfileLatency_OpensOnLatency()
    {
        await using var rig = await RunTestRig.CreateAsync(link => link with { LastLightProfile = ProfileKind.Latency });

        rig.Modal.SelectedProfile.Should().Be(ProfileKind.Latency);
        rig.Modal.ShowsLatencyDuration.Should().BeTrue();
        rig.Modal.LatencyLabel.Should().Be("Run for");
        rig.Modal.LatencyHelp.Should().Be("no load on the link · about 0.1 Mbit/s each way · keep the app open at both ends");
        rig.Modal.LatencyDurationText.Should().Be("1");
        rig.Modal.LatencyDurationUnit.Should().Be(DurationUnit.Minutes);
    }

    [Fact]
    public async Task Load_LastProfileHeavy_StillOpensOnQuickCheck()
    {
        await using var rig = await RunTestRig.CreateAsync(link => link with { LastLightProfile = ProfileKind.Throughput });

        rig.Modal.SelectedProfile.Should().Be(ProfileKind.QuickCheck);
    }

    [Fact]
    public async Task Load_RequestedHeavyWithoutRunAgain_OpensOnTheLightDefault()
    {
        await using var rig = await RunTestRig.CreateAsync(target: peer => new NavTarget.RunTest(peer, ProfileKind.CommissionLink));

        rig.Modal.SelectedProfile.Should().Be(ProfileKind.QuickCheck, "a heavy profile opens only for Run again");
    }

    [Fact]
    public async Task Load_RequestedLightProfile_OpensOnIt()
    {
        await using var rig = await RunTestRig.CreateAsync(target: peer => new NavTarget.RunTest(peer, ProfileKind.Latency));

        rig.Modal.SelectedProfile.Should().Be(ProfileKind.Latency);
    }

    [Fact]
    public async Task Load_RunAgainHeavy_OpensOnItWithValuesAndNoTick()
    {
        await using var rig = await RunTestRig.CreateAsync(target: peer => new NavTarget.RunTest(peer, ProfileKind.CommissionLink,
            new RunRequest(peer, ProfileKind.CommissionLink, TimeSpan.FromHours(2), 400, TimeSpan.FromSeconds(10), SnapshotBuilder.StartedBy)));

        rig.Modal.SelectedProfile.Should().Be(ProfileKind.CommissionLink);
        rig.Modal.RateText.Should().Be("400");
        rig.Modal.DurationPerDirectionText.Should().Be("10");
        rig.Modal.DurationPerDirectionUnit.Should().Be(DurationUnit.Seconds);
        rig.Modal.LatencyDurationText.Should().Be("2");
        rig.Modal.LatencyDurationUnit.Should().Be(DurationUnit.Hours);
        rig.Modal.LatencyLabel.Should().Be("Latency part for");
        rig.Modal.LatencyHelp.Should().Be("the idle latency part, before the load");
        rig.Modal.IsConfirmed.Should().BeFalse();
        rig.Modal.FooterHint.Should().Be("Tick the confirmation above to start");
        rig.Modal.StartCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task Title_UsesPairText()
    {
        await using var rig = await RunTestRig.CreateAsync();

        rig.Modal.Title.Should().Be("Run test · HQ ↔ Branch-02");
    }

    [Theory]
    [InlineData("ready", PeerReadiness.Ready, "Branch-02 is up · v1.0.0 · last test 09:12")]
    [InlineData("busy", PeerReadiness.BusyHeavy,
        "Branch-02 is running a heavy test for r.singh (from Branch-03) until 09:40. Quick check and Latency still work.")]
    [InlineData("closed", PeerReadiness.AppClosed, "Branch-02's app is closed since 08:40. Ask someone there to open Network Tester.")]
    [InlineData("unreachable", PeerReadiness.Unavailable, "Branch-02 has not answered for 2 min.")]
    [InlineData("notAllowed", PeerReadiness.BusyHeavy, "Branch-02 does not allow throughput tests from HQ. Quick check and Latency still work.")]
    [InlineData("localBusy", PeerReadiness.BusyHeavy,
        "HQ is serving a heavy test for r.singh (from Branch-03) until 09:40. Quick check and Latency still work.")]
    public async Task HeaderLine_EachPeerState_Theory(string state, PeerReadiness readiness, string expected)
    {
        var at0840 = TestTimes.Start.Date.AddHours(8).AddMinutes(40);
        var busy = new BusyInfo("r.singh", "Branch-03", new DateTimeOffset(TestTimes.Start.Date.AddHours(9).AddMinutes(40), TimeSpan.Zero));
        await using var rig = await RunTestRig.CreateAsync(
            status: state switch
            {
                "busy" => FakePeerDirectory.NewStatus() with { Busy = busy },
                "closed" => FakePeerDirectory.NewStatus(Reachability.NotRunning) with { LastHeardUtc = new DateTimeOffset(at0840, TimeSpan.Zero) },
                "unreachable" => FakePeerDirectory.NewStatus(Reachability.Unreachable) with { RunTestDisabledReason = "Branch-02 has not answered for 2 min" },
                _ => FakePeerDirectory.NewStatus(),
            },
            target: peer => new NavTarget.RunTest(peer, Again: state is "notAllowed" or "localBusy"
                ? new RunRequest(peer, ProfileKind.Throughput, null, 400, TimeSpan.FromSeconds(10), SnapshotBuilder.StartedBy)
                : null),
            preflight: (rig, request) => state switch
            {
                "notAllowed" => rig.Preflight(request, grants: [Refused(request, TestRejectReason.NotAllowed, "Branch-02 does not allow throughput tests from HQ.")]),
                "localBusy" => rig.Preflight(request) with { LocalBusy = busy, CanStart = false },
                _ => rig.Preflight(request),
            },
            lastTestUtc: state == "ready" ? TestTimes.Start : null);

        rig.Modal.HeaderLine.Should().Be(expected);
        rig.Modal.Readiness.Should().Be(readiness);
    }

    [Fact]
    public async Task Preflight_Unreachable_HeaderFromFailureAndStartOff()
    {
        await using var rig = await RunTestRig.CreateAsync(preflight: (rig, request) => rig.Preflight(request) with
        {
            Failure = DialFailure.TimedOut,
            FailureText = "No answer on port 47200 after 5 s",
            CanStart = false,
        });

        rig.Modal.Readiness.Should().Be(PeerReadiness.Unavailable);
        rig.Modal.HeaderLine.Should().Be("No answer on port 47200 after 5 s.");
        rig.Modal.Profiles.Should().OnlyContain(card => !card.IsEnabled);
        rig.Modal.FooterHint.Should().Be("Start is off: No answer on port 47200 after 5 s");
        rig.Modal.StartCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task AppClosed_DisablesEveryCardAndStart()
    {
        await using var rig = await RunTestRig.CreateAsync(status: FakePeerDirectory.NewStatus(Reachability.NotRunning));

        rig.Modal.Profiles.Should().OnlyContain(card => !card.IsEnabled);
        rig.Modal.FooterHint.Should().Be("Start is off: the other app is closed");
        rig.Modal.StartCommand.CanExecute(null).Should().BeFalse();
        rig.Modal.ShowsLatencyDuration.Should().BeFalse();
        rig.Runs.Preflights.Should().BeEmpty("a closed app is not contacted");
    }

    [Fact]
    public async Task BusyHeavy_DisablesOnlyHeavyCards()
    {
        var busy = new BusyInfo("r.singh", "Branch-03", TestTimes.Start.AddMinutes(28));
        await using var rig = await RunTestRig.CreateAsync(status: FakePeerDirectory.NewStatus() with { Busy = busy });

        rig.Modal.Profiles.Where(card => card.IsEnabled).Select(card => card.Profile).Should().Equal(ProfileKind.QuickCheck, ProfileKind.Latency);
        rig.Modal.StartCommand.CanExecute(null).Should().BeTrue("Quick check still works");
        rig.Card(ProfileKind.Throughput).PickCommand.CanExecute(null).Should().BeFalse();
        rig.Card(ProfileKind.Latency).PickCommand.Execute(null);
        rig.Modal.SelectedProfile.Should().Be(ProfileKind.Latency);
        rig.Modal.StartCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public async Task BusyHeavy_RunAgainHeavy_FooterSaysStartIsOff()
    {
        var busy = new BusyInfo("r.singh", "Branch-03", TestTimes.Start.AddMinutes(28));
        await using var rig = await RunTestRig.CreateAsync(
            status: FakePeerDirectory.NewStatus() with { Busy = busy },
            target: peer => new NavTarget.RunTest(peer, Again: new RunRequest(peer, ProfileKind.Throughput, null, 400, TimeSpan.FromSeconds(10), SnapshotBuilder.StartedBy)));

        rig.Modal.SelectedProfile.Should().Be(ProfileKind.Throughput);
        rig.Modal.FooterHint.Should().Be("Start is off: the device is busy with a heavy test");
        rig.Modal.ShowsHeavyFields.Should().BeFalse();
        rig.Modal.LoadBox.Should().BeNull();
        rig.Modal.StartCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task Cards_TextsMatchMockup()
    {
        await using var rig = await RunTestRig.CreateAsync();

        rig.Modal.Profiles.Select(p => (p.Name, p.Description, p.DurationText, p.IsHeavy)).Should().Equal(
            ("Quick check", "Connect time and latency. No load on the link.", "about 30 s", false),
            ("Latency", "Full UDP echo: RTT, loss by direction, jitter. You choose how long.", "1 min to 24 h", false),
            ("Throughput", "TCP, one direction after the other. You choose rate and time.", "10 s to 1 h each way · loads link", true),
            ("Commission link", "Everything, plus latency while loaded. You choose rate and times.", "about 2 min by default · loads link", true));
    }

    [Fact]
    public async Task Phases_EachProfile_ComeFromPlanner()
    {
        await using var rig = await RunTestRig.CreateAsync();

        rig.Modal.Phases.Select(p => (p.Number, p.Name, p.Detail)).Should().Equal(
            ("1", "Connecting", ""), ("2", "Connect time", "10 tries"), ("3", "Latency", "30 s at 50 pps · small + large packets"), ("4", "Saving", ""));

        rig.Pick(ProfileKind.CommissionLink);

        rig.Modal.Phases.Should().HaveCount(8);
        rig.Modal.Phases[4].Name.Should().Be("Throughput HQ → Branch-02 (with latency)");
        rig.Modal.Phases[4].Detail.Should().Be("2 s warm-up + 10 s");
        rig.Modal.Phases[5].Name.Should().Be("Throughput Branch-02 → HQ (with latency)");
        rig.Modal.Phases.Select(p => p.Name).Should().Contain(["Find MTU", "Latency after load"]);
    }

    [Theory]
    [InlineData("0", DurationUnit.Minutes)]
    [InlineData("25", DurationUnit.Hours)]
    public async Task LatencyDuration_OutOfRange_ShowsValidatorMessage(string text, DurationUnit unit)
    {
        await using var rig = await RunTestRig.CreateAsync(link => link with { LastLightProfile = ProfileKind.Latency });

        rig.Modal.LatencyDurationUnit = unit;
        rig.Modal.LatencyDurationText = text;

        rig.Modal.LatencyDurationError.Should().Be("Enter 1 minute to 24 hours.");
        rig.Modal.IsLatencyDurationInvalid.Should().BeTrue();
        rig.Modal.StartCommand.CanExecute(null).Should().BeFalse();
    }

    [Theory]
    [InlineData("0")]
    [InlineData("801")]
    public async Task Rate_OutOfRange_ShowsValidatorMessage(string rate)
    {
        await using var rig = await RunTestRig.CreateAsync();
        rig.Pick(ProfileKind.Throughput);

        rig.Modal.RateText = rate;

        rig.Modal.RateError.Should().Be("Enter 1 to 800 Mbit/s (the link speed set in Edit device).");
        rig.Modal.RatePercentText.Should().Be("link speed 800 Mbit/s");
        rig.Modal.FooterHint.Should().Be("Fix the rate or duration above to start");
        rig.Modal.StartCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task Rate_AboveHalf_RedBoxAndPercentLine()
    {
        await using var rig = await RunTestRig.CreateAsync();
        rig.Pick(ProfileKind.Throughput);

        rig.Modal.RateText = "600";

        rig.Modal.IsRateAboveHalf.Should().BeTrue();
        rig.Modal.IsRateInvalid.Should().BeTrue("the box border is red above half too");
        rig.Modal.RatePercentText.Should().Be("75 % of the 800 Mbit/s link speed · above half");
        rig.Modal.LoadBox!.IsRed.Should().BeTrue();
        rig.Modal.LoadBox.TickText.Should().Be("I understand this uses 75 % of the production link and will affect users for about 20 s");
    }

    [Fact]
    public async Task Rate_AtHalf_AmberBox()
    {
        await using var rig = await RunTestRig.CreateAsync();
        rig.Pick(ProfileKind.Throughput);

        rig.Modal.RateText.Should().Be("400", "the default is half the link speed");
        rig.Modal.IsRateAboveHalf.Should().BeFalse();
        rig.Modal.RatePercentText.Should().Be("50 % of the 800 Mbit/s link speed");
        var box = rig.Modal.LoadBox!;
        box.IsRed.Should().BeFalse();
        box.RateText.Should().Be("400 Mbit/s (50 %)");
        box.LoadLine1.Should().Be("10 s HQ → Branch-02,");
        box.LoadLine2.Should().Be("then 10 s Branch-02 → HQ");
        box.WarningText.Should().Be("Users on this link may notice it while it runs. Half of the link or less leaves room for them.");
        box.TickText.Should().Be("I understand this loads the production link for about 20 s");
        box.VolumeText.Should().Be("about 1.0 GB");
        box.LongLoadText.Should().BeNull();
    }

    [Fact]
    public async Task DurationPerDirection_Over5Minutes_AddsLongLoadLine()
    {
        await using var rig = await RunTestRig.CreateAsync();
        rig.Pick(ProfileKind.Throughput);

        rig.Modal.DurationPerDirectionUnit = DurationUnit.Minutes;
        rig.Modal.DurationPerDirectionText = "6";

        rig.Modal.LoadBox!.LongLoadText.Should().Be("Long load: Branch-02 can refuse a duration above its own limit, and Stop ends it at any time.");
        rig.Modal.DurationPerDirectionError.Should().BeNull();
    }

    [Fact]
    public async Task DurationPerDirection_OutOfRange_ShowsValidatorMessage()
    {
        await using var rig = await RunTestRig.CreateAsync();
        rig.Pick(ProfileKind.Throughput);

        rig.Modal.DurationPerDirectionText = "4";

        rig.Modal.DurationPerDirectionError.Should().Be("Enter 5 seconds to 1 hour.");
        rig.Modal.IsDurationPerDirectionInvalid.Should().BeTrue();
        rig.Modal.FooterHint.Should().Be("Fix the rate or duration above to start");
    }

    [Fact]
    public async Task BlankLinkSpeed_DefaultsTo50AndCapsAt100()
    {
        await using var rig = await RunTestRig.CreateAsync(link => link with { LinkSpeedMbps = null });
        rig.Pick(ProfileKind.Throughput);

        rig.Modal.RateText.Should().Be("50");
        rig.Modal.RateText = "101";
        rig.Modal.RateError.Should().Be("Enter 1 to 100 Mbit/s (no link speed set in Edit device).");
    }

    [Theory]
    [InlineData("rate")]
    [InlineData("duration")]
    [InlineData("unit")]
    [InlineData("profile")]
    public async Task Tick_ClearedByRateDurationUnitAndProfileChanges_Theory(string change)
    {
        await using var rig = await RunTestRig.CreateAsync();
        rig.Pick(ProfileKind.CommissionLink);
        rig.Modal.IsConfirmed = true;

        switch (change)
        {
            case "rate":
                rig.Modal.RateText = "300";
                break;
            case "duration":
                rig.Modal.DurationPerDirectionText = "20";
                break;
            case "unit":
                rig.Modal.DurationPerDirectionUnit = DurationUnit.Minutes;
                break;
            default:
                rig.Pick(ProfileKind.Throughput);
                break;
        }

        rig.Modal.IsConfirmed.Should().BeFalse("G5");
    }

    [Fact]
    public async Task Tick_LatencyDurationChange_KeepsIt()
    {
        await using var rig = await RunTestRig.CreateAsync();
        rig.Pick(ProfileKind.CommissionLink);
        rig.Modal.IsConfirmed = true;

        rig.Modal.LatencyDurationText = "2";

        rig.Modal.IsConfirmed.Should().BeTrue("the mockup's setDur keeps the tick (G5)");
    }

    [Fact]
    public async Task Heavy_NotTicked_FooterAsksForTick()
    {
        await using var rig = await RunTestRig.CreateAsync();
        rig.Pick(ProfileKind.Throughput);

        rig.Modal.FooterHint.Should().Be("Tick the confirmation above to start");
        rig.Modal.StartCommand.CanExecute(null).Should().BeFalse();

        rig.Modal.IsConfirmed = true;

        rig.Modal.FooterHint.Should().Be("Total about 24 s · Stop ends it within 1 s and keeps what was measured");
        rig.Modal.StartCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public async Task Preflight_GrantBelowRequest_ShowsGrantTextAndUsesGrantInLoadBox()
    {
        await using var rig = await RunTestRig.CreateAsync(preflight: (rig, request) => request.Profile == ProfileKind.Throughput
            ? rig.Preflight(request, grants: GrantRate(rig, request, 600, "Branch-02 allows at most 600 Mbit/s, so the test runs at that."))
            : rig.Preflight(request));
        rig.Pick(ProfileKind.Throughput);
        rig.Modal.RateText = "700";

        rig.Shell.Time.Advance(RunTestViewModel.PreflightDebounce);

        rig.Modal.GrantText.Should().Be("Branch-02 allows at most 600 Mbit/s, so the test runs at that.");
        rig.Modal.LoadBox!.RateText.Should().Be("600 Mbit/s (75 %)");
        rig.Modal.LoadBox.IsRed.Should().BeTrue();
    }

    [Fact]
    public async Task Preflight_DebouncedAndCancelled()
    {
        var pending = new List<TaskCompletionSource<RunPreflight>>();
        await using var rig = await RunTestRig.CreateAsync();
        rig.Pick(ProfileKind.Throughput);
        rig.Shell.Time.Advance(RunTestViewModel.PreflightDebounce);
        rig.Runs.OnPreflight = (_, _) =>
        {
            var answer = new TaskCompletionSource<RunPreflight>();
            pending.Add(answer);
            return answer.Task;
        };
        var before = rig.Runs.Preflights.Count;

        rig.Modal.RateText = "100";
        rig.Shell.Time.Advance(TimeSpan.FromMilliseconds(100));
        rig.Modal.RateText = "200";
        rig.Shell.Time.Advance(TimeSpan.FromMilliseconds(100));
        rig.Modal.RateText = "300";
        rig.Shell.Time.Advance(RunTestViewModel.PreflightDebounce);

        rig.Runs.Preflights.Count.Should().Be(before + 1, "three edits inside 300 ms ask once (G6)");
        rig.Runs.Preflights.Last().Request.RateMbps.Should().Be(300);
        var first = rig.Runs.Preflights.Last().Token;

        rig.Modal.RateText = "350";
        rig.Shell.Time.Advance(RunTestViewModel.PreflightDebounce);

        rig.Runs.Preflights.Count.Should().Be(before + 2);
        first.IsCancellationRequested.Should().BeTrue("the earlier preflight is cancelled when the next one starts");
    }

    [Fact]
    public async Task Start_Success_ClosesThenNavigatesToRunDetail()
    {
        RunTestViewModel? modal = null;
        DialogsProbe? probe = null;
        await using var rig = await RunTestRig.CreateAsync(configure: services => services.AddKeyedTransient<ViewModelBase>(
            typeof(NavTarget.RunDetail), (_, _) => probe = new DialogsProbe(() => modal!)));
        modal = rig.Modal;
        var session = new FakeRunSession(SnapshotBuilder.ForProfile(rig.PeerId, ProfileKind.QuickCheck, running: true));
        rig.Runs.OnStart = (_, _) => Task.FromResult<IRunSession>(session);
        var shown = rig.Shell.Dialogs.ShowAsync(rig.Modal);

        await rig.Modal.StartCommand.ExecuteAsync(null);

        (await AsyncAssert.CompletesAsync(rig.Modal.Completion)).Should().Be(session.Id);
        await AsyncAssert.CompletesAsync(shown);
        rig.Shell.Navigation.Current.Should().Be(new NavTarget.RunDetail(session.Id));
        probe!.ModalWasClosed.Should().BeTrue("G8: the scrim is gone before Run detail loads");
        rig.Runs.Starts.Should().ContainSingle().Which.Should().Be(
            new RunRequest(rig.PeerId, ProfileKind.QuickCheck, null, null, null, new ReportedUser("a.lee", "HQ")));
    }

    [Fact]
    public async Task Start_LightProfile_SavesLastLightProfile()
    {
        await using var rig = await RunTestRig.CreateAsync();
        rig.Pick(ProfileKind.Latency);
        rig.Runs.OnStart = (_, _) => Task.FromResult<IRunSession>(new FakeRunSession(SnapshotBuilder.ForProfile(rig.PeerId, ProfileKind.Latency, true)));

        await rig.Modal.StartCommand.ExecuteAsync(null);

        rig.Shell.Peers.SavedLinks.Should().ContainSingle().Which.LastLightProfile.Should().Be(ProfileKind.Latency);
    }

    [Fact]
    public async Task Start_Heavy_DoesNotSave()
    {
        await using var rig = await RunTestRig.CreateAsync();
        rig.Pick(ProfileKind.Throughput);
        rig.Modal.IsConfirmed = true;
        rig.Runs.OnStart = (_, _) => Task.FromResult<IRunSession>(new FakeRunSession(SnapshotBuilder.ForProfile(rig.PeerId, ProfileKind.Throughput, true)));

        await rig.Modal.StartCommand.ExecuteAsync(null);

        rig.Runs.Starts.Should().ContainSingle().Which.RateMbps.Should().Be(400);
        rig.Shell.Peers.SavedLinks.Should().BeEmpty();
    }

    [Fact]
    public async Task Start_CoordinatorThrows_ShowsInlineErrorKeepsValues()
    {
        await using var rig = await RunTestRig.CreateAsync();
        rig.Pick(ProfileKind.Throughput);
        rig.Modal.RateText = "300";
        rig.Modal.IsConfirmed = true;
        rig.Runs.OnStart = (_, _) => Task.FromException<IRunSession>(new InvalidOperationException("A Latency run is already in progress on this pair."));

        await rig.Modal.StartCommand.ExecuteAsync(null);

        rig.Modal.StartErrorText.Should().Be("Could not start: A Latency run is already in progress on this pair.");
        rig.Modal.RateText.Should().Be("300");
        rig.Modal.SelectedProfile.Should().Be(ProfileKind.Throughput);
        rig.Modal.IsConfirmed.Should().BeTrue();
        rig.Modal.IsCloseBlocked.Should().BeFalse();
        rig.Modal.Completion.IsCompleted.Should().BeFalse("the modal stays open");
    }

    [Fact]
    public async Task Start_DoubleInvoke_StartsOnce()
    {
        await using var rig = await RunTestRig.CreateAsync();
        var gate = new TaskCompletionSource<IRunSession>();
        rig.Runs.OnStart = (_, _) => gate.Task;

        var first = rig.Modal.StartCommand.ExecuteAsync(null);
        rig.Modal.IsCloseBlocked.Should().BeTrue("G7");
        rig.Modal.StartCommand.CanExecute(null).Should().BeFalse();
        var second = rig.Modal.StartCommand.ExecuteAsync(null);
        gate.SetResult(new FakeRunSession(SnapshotBuilder.ForProfile(rig.PeerId, ProfileKind.QuickCheck, true)));
        await first;
        await second;

        rig.Runs.Starts.Should().ContainSingle();
    }

    [Fact]
    public async Task Close_WhileStarting_IsRefused()
    {
        await using var rig = await RunTestRig.CreateAsync();
        var gate = new TaskCompletionSource<IRunSession>();
        rig.Runs.OnStart = (_, _) => gate.Task;

        var start = rig.Modal.StartCommand.ExecuteAsync(null);

        rig.Modal.CloseModalCommand.CanExecute(null).Should().BeFalse();
        gate.SetException(new InvalidOperationException("refused"));
        await start;
        rig.Modal.CloseModalCommand.CanExecute(null).Should().BeTrue();
    }

    private static PhaseGrant Refused(RunRequest request, TestRejectReason reason, string text)
    {
        var plan = ProfilePlanner.Plan(request, "HQ", "Branch-02", RunTestRig.Link(default));
        var spec = plan.Phases.SelectMany(p => p.Specs).OfType<TcpThroughputSpec>().First();
        return new PhaseGrant(PhaseKind.ThroughputForward, spec, null, [], reason, text);
    }

    private static PhaseGrant[] GrantRate(RunTestRig rig, RunRequest request, int rate, string reason)
    {
        var plan = ProfilePlanner.Plan(request, "HQ", "Branch-02", rig.LinkSettings);
        return
        [
            .. plan.Phases.SelectMany(p => p.Specs.OfType<TcpThroughputSpec>().Select(spec =>
                new PhaseGrant(p.Kind, spec, spec with { RateMbps = rate }, [reason], null, null))),
        ];
    }

    /// <summary>The Run detail screen as navigation loads it: records whether the modal was already down (G8).</summary>
    private sealed class DialogsProbe(Func<RunTestViewModel> modal) : ViewModelBase(NullLogger.Instance)
    {
        public bool ModalWasClosed { get; private set; }

        public override Task LoadAsync(NavTarget target, CancellationToken ct)
        {
            ModalWasClosed = modal().Completion.IsCompleted;
            return Task.CompletedTask;
        }
    }

    private sealed class RunTestRig : IAsyncDisposable
    {
        private RunTestRig(ShellHarness shell, PeerView peer)
        {
            Shell = shell;
            PeerId = peer.Peer.Id;
            LinkSettings = peer.Link;
            Modal = new RunTestViewModel(shell.Runs, shell.RunQueries, shell.Peers, shell.Devices, shell.SystemInfo, shell.Navigation, shell.Ui,
                shell.Time, NullLogger<RunTestViewModel>.Instance);
        }

        public ShellHarness Shell { get; }

        public DeviceId PeerId { get; }

        public LinkSettings LinkSettings { get; }

        public FakeRunCoordinator Runs => Shell.Runs;

        public RunTestViewModel Modal { get; }

        public static LinkSettings Link(DeviceId peer) => LinkSettings.DefaultFor(peer) with { LinkSpeedMbps = 800 };

        public static async Task<RunTestRig> CreateAsync(
            Func<LinkSettings, LinkSettings>? link = null,
            PeerStatus? status = null,
            Func<DeviceId, NavTarget.RunTest>? target = null,
            Func<RunTestRig, RunRequest, RunPreflight>? preflight = null,
            DateTimeOffset? lastTestUtc = null,
            Action<IServiceCollection>? configure = null)
        {
            var shell = await ShellHarness.CreateAsync(configure);
            var peer = FakePeerDirectory.NewPeer("Branch-02");
            var view = new PeerView(peer, (link ?? (l => l))(Link(peer.Id)), status ?? FakePeerDirectory.NewStatus());
            shell.Peers.Add(view);
            var rig = new RunTestRig(shell, view);
            rig.Runs.OnPreflight = (request, _) => Task.FromResult(preflight?.Invoke(rig, request) ?? rig.Preflight(request));
            if (lastTestUtc is { } last)
            {
                shell.RunQueries.Listed.Add(new RunListItem(RunId.New(), last, ProfileKind.QuickCheck, "Quick check", "12.4 ms p50", "All green",
                    Domain.Badges.Level.Green, "a.lee (reported by HQ)", "Completed", Domain.Badges.Level.Green));
            }

            await rig.Modal.LoadAsync((target ?? (id => new NavTarget.RunTest(id)))(peer.Id), CancellationToken.None);
            return rig;
        }

        public RunPreflight Preflight(RunRequest request, IReadOnlyList<PhaseGrant>? grants = null) =>
            new(ProfilePlanner.Plan(request, "HQ", "Branch-02", LinkSettings), grants ?? [], null, null, null, null, null,
                CanStart: grants?.All(g => g.Reject is null) ?? true);

        public ProfileCardViewModel Card(ProfileKind profile) => Modal.Profiles.Single(card => card.Profile == profile);

        public void Pick(ProfileKind profile) => Card(profile).PickCommand.Execute(null);

        public ValueTask DisposeAsync()
        {
            Modal.Cancel();
            return Shell.DisposeAsync();
        }
    }
}

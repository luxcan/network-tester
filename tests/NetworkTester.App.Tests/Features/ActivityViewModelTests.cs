using NetworkTester.App.Features.Activity;
using NetworkTester.App.Navigation;
using NetworkTester.App.Tests.Support;
using NetworkTester.Domain.Activity;
using NetworkTester.Domain.Runs;
using NetworkTester.Engine.Persistence;
using NetworkTester.Tests.Shared;

namespace NetworkTester.App.Tests.Features;

/// <summary>The Activity tab (Activity.dc.html, PRP 19 § 5): filters, rows as stored, links, limit, export.</summary>
public sealed class ActivityViewModelTests
{
    private static readonly DateTimeOffset s_now = TestTimes.Start;

    [Fact]
    public async Task ActivityViewModel_Defaults_AllDevicesAllEventsLast7Days()
    {
        await using var rig = await ActivityRig.CreateAsync();

        await rig.OpenAsync();

        rig.Screen.Device.Text.Should().Be("All devices");
        rig.Screen.Kind.Text.Should().Be("All events");
        rig.Screen.When.Text.Should().Be("Last 7 days");
        rig.Screen.DeviceOptions.Select(o => o.Text).Should().Equal("All devices", "Branch-02", "Branch-06");
        rig.Screen.KindOptions.Select(o => o.Text).Should().Equal("All events", "Tests", "App closed", "Refused connections", "Limits changed",
            "Paired", "Revoked", "Identity changed", "Address changed", "Settings changed", "Find MTU", "Self-test", "Remove from this PC");
        rig.Screen.WhenOptions.Select(o => o.Text).Should().Equal("Last 24 hours", "Last 7 days", "Last 30 days", "Last 180 days");
        var query = rig.Shell.Activity.Queries.Should().ContainSingle().Subject;
        query.Should().Be(new ActivityQuery(null, null, s_now.AddDays(-7), s_now.AddMinutes(1), 2_000));
    }

    [Fact]
    public async Task ActivityViewModel_DeviceAndKindFilters_PassPeerIdAndKind()
    {
        await using var rig = await ActivityRig.CreateAsync();
        await rig.OpenAsync();

        rig.Screen.Device = rig.Screen.DeviceOptions.Single(o => o.Text == "Branch-02");
        rig.Screen.Kind = rig.Screen.KindOptions.Single(o => o.Text == "Tests");
        rig.Screen.When = rig.Screen.WhenOptions.Single(o => o.Text == "Last 30 days");

        var query = rig.Shell.Activity.Queries[^1];
        query.PeerId.Should().Be(rig.Shell.Peers.Find("Branch-02").Peer.Id);
        query.Kind.Should().Be(ActivityKind.Test);
        query.FromUtc.Should().Be(s_now.AddDays(-30));
    }

    [Fact]
    public async Task ActivityViewModel_TestRow_EventIsLinkToRunDetail_NonTestRowIsPlain()
    {
        await using var rig = await ActivityRig.CreateAsync();
        var run = RunId.New();
        await rig.AddAsync(Entry(s_now.AddMinutes(-1), ActivityKind.Test, "Commission link", run, OutcomeTone.Normal));
        await rig.AddAsync(Entry(s_now.AddMinutes(-2), ActivityKind.Paired, "Paired", null, OutcomeTone.Normal));
        await rig.OpenAsync();

        rig.Screen.Rows[0].IsRunLink.Should().BeTrue();
        rig.Screen.Rows[1].IsRunLink.Should().BeFalse();
        await rig.Screen.OpenRunCommand.ExecuteAsync(rig.Screen.Rows[0]);

        rig.Shell.Navigation.Current.Should().Be(new NavTarget.RunDetail(run));
    }

    [Fact]
    public async Task ActivityViewModel_OutcomeTone_CopiedFromEntry()
    {
        await using var rig = await ActivityRig.CreateAsync();
        await rig.AddAsync(Entry(s_now.AddMinutes(-1), ActivityKind.Test, "Quick check", RunId.New(), OutcomeTone.Warn) with
        {
            OutcomeText = "Stopped by a.lee at 0:14 · partial",
        });
        await rig.AddAsync(new ActivityEntry(0, s_now.AddMinutes(-2), ActivityKind.RefusedConnections, "Refused connections", "from 203.0.113.7",
            "not a paired device", string.Empty, null, "14 refused in 5 min, dropped silently", OutcomeTone.Error, null, null));
        await rig.AddAsync(Entry(s_now.AddMinutes(-3), ActivityKind.AppClosed, "App closed", null, OutcomeTone.Muted) with
        {
            OutcomeText = "Not running (app closed)",
        });
        await rig.OpenAsync();

        rig.Screen.Rows.Select(r => r.Tone).Should().Equal(OutcomeTone.Warn, OutcomeTone.Error, OutcomeTone.Muted);
        rig.Screen.Rows[1].Should().Be(new ActivityRowViewModel("Today 09:10", "Refused connections", null, "from 203.0.113.7", "not a paired device",
            "—", "—", "14 refused in 5 min, dropped silently", OutcomeTone.Error), "PRP 07's aggregated row is shown unchanged");
    }

    [Fact]
    public async Task ActivityViewModel_LimitReached_ShowsLimitText()
    {
        await using var rig = await ActivityRig.CreateAsync();
        for (var i = 0; i < ActivityViewModel.RowLimit; i++)
        {
            await rig.AddAsync(Entry(s_now.AddSeconds(-i - 1), ActivityKind.Paired, "Paired", null, OutcomeTone.Normal));
        }

        await rig.OpenAsync();

        rig.Screen.Rows.Should().HaveCount(2_000);
        rig.Screen.LimitText.Should().Be("Showing the latest 2,000 events. Narrow the filters to see older ones.");
    }

    [Fact]
    public async Task ActivityViewModel_MissingValues_ShowDash()
    {
        await using var rig = await ActivityRig.CreateAsync();
        await rig.AddAsync(Entry(s_now.AddDays(-2), ActivityKind.AppClosed, "App closed", null, OutcomeTone.Muted) with
        {
            DevicesText = "DR-Site",
            StartedByText = string.Empty,
            GrantedText = string.Empty,
        });
        await rig.AddAsync(Entry(s_now.AddHours(-1), ActivityKind.Test, "Commission link", RunId.New(), OutcomeTone.Normal) with { VolumeBytes = 1_000_000_000 });
        await rig.OpenAsync();

        rig.Screen.Rows[0].Volume.Should().Be("1.0 GB");
        var closed = rig.Screen.Rows[1];
        closed.Time.Should().Be("13 Jan");
        closed.StartedBy.Should().Be("—");
        closed.Granted.Should().Be("—");
        closed.Volume.Should().Be("—");
        closed.IsStartedByMissing.Should().BeTrue();
        closed.IsVolumeMissing.Should().BeTrue();
        closed.IsDevicesMissing.Should().BeFalse();
    }

    [Fact]
    public async Task ActivityViewModel_NoRows_ShowsEmptyText()
    {
        await using var rig = await ActivityRig.CreateAsync();

        await rig.OpenAsync();

        rig.Screen.EmptyText.Should().Be("No events match these filters.");
    }

    [Fact]
    public async Task ActivityViewModel_ExportCsv_WritesTheFilteredQueryAndRefreshes()
    {
        await using var rig = await ActivityRig.CreateAsync();
        var folder = Path.Combine(rig.Shell.Sandbox.Root, "exports");
        Directory.CreateDirectory(folder);
        rig.Shell.Settings.Set(SettingKeys.ExportFolder, folder);
        rig.Shell.Exporter.Rows = 3;
        await rig.OpenAsync();
        rig.Screen.Kind = rig.Screen.KindOptions.Single(o => o.Value == ActivityKind.RefusedConnections);
        var queries = rig.Shell.Activity.Queries.Count;

        await rig.Screen.ExportCsvCommand.ExecuteAsync(null);

        var call = rig.Shell.Exporter.Calls.Should().ContainSingle().Subject;
        call.Kind.Should().Be("activity");
        ((ActivityQuery)call.Subject).Kind.Should().Be(ActivityKind.RefusedConnections);
        rig.Screen.Feedback.Text.Should().Be("Exported 3 rows to " + Path.Combine(folder, "activity.csv"));
        rig.Shell.Activity.Queries.Should().HaveCount(queries + 1, "the list refreshes after an export (§ 8 Q7)");
    }

    [Fact]
    public async Task ActivityViewModel_ShownTab_RefreshesEveryMinute_UntilUnloaded()
    {
        await using var rig = await ActivityRig.CreateAsync();
        await rig.OpenAsync();

        rig.Shell.Time.Advance(TimeSpan.FromMinutes(1));
        rig.Shell.Activity.Queries.Should().HaveCount(2);

        rig.Screen.Unload();
        rig.Shell.Time.Advance(TimeSpan.FromMinutes(3));
        rig.Shell.Activity.Queries.Should().HaveCount(2);
    }

    private static ActivityEntry Entry(DateTimeOffset utc, ActivityKind kind, string eventText, RunId? run, OutcomeTone tone) =>
        new(0, utc, kind, eventText, "HQ ↔ Branch-02", "a.lee on HQ", "50 pps · 30 s", run is null ? null : 100_000, "Completed", tone, run, null);

    private sealed class ActivityRig : IAsyncDisposable
    {
        private ActivityRig(ShellHarness shell)
        {
            Shell = shell;
            Screen = shell.NewActivity();
        }

        public ShellHarness Shell { get; }

        public ActivityViewModel Screen { get; }

        public static async Task<ActivityRig> CreateAsync()
        {
            var shell = await ShellHarness.CreateAsync();
            shell.Peers.Add("Branch-02");
            shell.Peers.Add("Branch-06", revokedUtc: s_now.AddDays(-4));
            return new ActivityRig(shell);
        }

        public Task OpenAsync() => Screen.LoadAsync(new NavTarget.Activity(), CancellationToken.None);

        public Task AddAsync(ActivityEntry entry) => Shell.Activity.AppendAsync(entry, CancellationToken.None);

        public async ValueTask DisposeAsync()
        {
            Screen.Unload();
            await Shell.DisposeAsync();
        }
    }
}

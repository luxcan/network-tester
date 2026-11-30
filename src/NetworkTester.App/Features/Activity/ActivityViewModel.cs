using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using NetworkTester.App.Infrastructure;
using NetworkTester.App.Navigation;
using NetworkTester.App.Shell;
using NetworkTester.Domain.Activity;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Formatting;
using NetworkTester.Engine.Export;
using NetworkTester.Engine.Peers;
using NetworkTester.Engine.Persistence;

namespace NetworkTester.App.Features.Activity;

/// <summary>
/// The Activity tab (Activity.dc.html, FEATURES 2.7.9): every event of this device, newest first, filtered by Device / Kind /
/// When, at most 2,000 rows. Test rows open Run detail. The texts are the writers' (PRP 07's refused-connections rows
/// included, unchanged); nothing is recomposed here. Refreshed on every visit, on a filter change, after an export and once
/// a minute while shown (§ 8 Q7). Export CSV writes the filtered list.
/// </summary>
public sealed partial class ActivityViewModel : ViewModelBase
{
    public const int RowLimit = 2_000;
    public const string EmptyMessage = "No events match these filters.";

    internal static readonly TimeSpan RefreshInterval = TimeSpan.FromMinutes(1);

    private static readonly FilterOption<DeviceId?> s_allDevices = new("All devices", null);

    private readonly IActivityLog _activity;
    private readonly IPeerDirectory _peers;
    private readonly INavigationService _navigation;
    private readonly IRunExporter _exporter;
    private readonly IUiDispatcher _ui;
    private readonly TimeProvider _time;
    private ITimer? _refresh;
    private bool _shown;
    private int _version;

    public ActivityViewModel(IActivityLog activity, IPeerDirectory peers, INavigationService navigation, IRunExporter exporter,
        ExportFeedback feedback, IUiDispatcher ui, TimeProvider time, ILogger<ActivityViewModel> logger)
        : base(logger)
    {
        ArgumentNullException.ThrowIfNull(activity);
        ArgumentNullException.ThrowIfNull(peers);
        ArgumentNullException.ThrowIfNull(navigation);
        ArgumentNullException.ThrowIfNull(exporter);
        ArgumentNullException.ThrowIfNull(feedback);
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(time);
        _activity = activity;
        _peers = peers;
        _navigation = navigation;
        _exporter = exporter;
        _ui = ui;
        _time = time;
        Feedback = feedback;
        KindOptions =
        [
            new("All events", null),
            new("Tests", ActivityKind.Test),
            new("App closed", ActivityKind.AppClosed),
            new("Refused connections", ActivityKind.RefusedConnections),
            new("Limits changed", ActivityKind.LimitsChanged),
            new("Paired", ActivityKind.Paired),
            new("Revoked", ActivityKind.Revoked),
            new("Identity changed", ActivityKind.IdentityChanged),
            new("Address changed", ActivityKind.AddressChanged),
            new("Settings changed", ActivityKind.SettingsChanged),
            new("Find MTU", ActivityKind.FindMtu),
            new("Self-test", ActivityKind.SelfTest),
            new("Remove from this PC", ActivityKind.RemoveFromPc),
        ];
        WhenOptions =
        [
            new("Last 24 hours", TimeSpan.FromHours(24)),
            new("Last 7 days", TimeSpan.FromDays(7)),
            new("Last 30 days", TimeSpan.FromDays(30)),
            new("Last 180 days", TimeSpan.FromDays(180)),
        ];
        DeviceOptions = [s_allDevices];
        Device = s_allDevices;
        Kind = KindOptions[0];
        When = WhenOptions[1];
    }

    public ExportFeedback Feedback { get; }

    public string DeviceLabel { get; } = "Device";

    public string KindLabel { get; } = "Kind";

    public string WhenLabel { get; } = "When";

    /// <summary>"All devices", then the peers by name (revoked last, PRP 08's order).</summary>
    [ObservableProperty]
    public partial IReadOnlyList<FilterOption<DeviceId?>> DeviceOptions { get; private set; }

    public IReadOnlyList<FilterOption<ActivityKind?>> KindOptions { get; }

    public IReadOnlyList<FilterOption<TimeSpan>> WhenOptions { get; }

    [ObservableProperty]
    public partial FilterOption<DeviceId?> Device { get; set; }

    [ObservableProperty]
    public partial FilterOption<ActivityKind?> Kind { get; set; }

    [ObservableProperty]
    public partial FilterOption<TimeSpan> When { get; set; }

    public ObservableCollection<ActivityRowViewModel> Rows { get; } = [];

    /// <summary>"Showing the latest 2,000 events. Narrow the filters to see older ones." when the limit is reached.</summary>
    [ObservableProperty]
    public partial string? LimitText { get; private set; }

    [ObservableProperty]
    public partial string? EmptyText { get; private set; }

    public override Task LoadAsync(NavTarget target, CancellationToken ct)
    {
        _shown = true;
        _peers.Changed -= OnPeersChanged;
        _peers.Changed += OnPeersChanged;
        ApplyPeers();
        _refresh?.Dispose();
        _refresh = _time.CreateTimer(_ => _ui.Post(OnRefreshTick), null, RefreshInterval, RefreshInterval);
        return RunSafeAsync(RefreshAsync, "Could not read the activity", ct);
    }

    public override void Unload()
    {
        _shown = false;
        _peers.Changed -= OnPeersChanged;
        _refresh?.Dispose();
        _refresh = null;
    }

    /// <summary>The query the filters describe: [now − When, now + 1 min) so a row written this second is not missed.</summary>
    internal ActivityQuery CurrentQuery()
    {
        var now = _time.GetUtcNow();
        return new ActivityQuery(Device.Value, Kind.Value, now - When.Value, now + TimeSpan.FromMinutes(1), RowLimit);
    }

    partial void OnDeviceChanged(FilterOption<DeviceId?> value) => RefreshIfShown();

    partial void OnKindChanged(FilterOption<ActivityKind?> value) => RefreshIfShown();

    partial void OnWhenChanged(FilterOption<TimeSpan> value) => RefreshIfShown();

    [RelayCommand]
    private Task OpenRunAsync(ActivityRowViewModel? row) =>
        row?.RunId is { } id
            ? RunSafeAsync(ct => _navigation.NavigateAsync(new NavTarget.RunDetail(id), ct), "Could not open the run", CancellationToken.None)
            : Task.CompletedTask;

    [RelayCommand]
    private async Task ExportCsvAsync(CancellationToken ct)
    {
        var query = CurrentQuery();
        await Feedback.ExportAsync((folder, token) => _exporter.ExportActivityAsync(query, folder, token), ct).ConfigureAwait(true);
        await RunSafeAsync(RefreshAsync, "Could not read the activity", ct).ConfigureAwait(true);
    }

    private void RefreshIfShown()
    {
        if (_shown)
        {
            _ = RunSafeAsync(RefreshAsync, "Could not read the activity", CancellationToken.None);
        }
    }

    private void OnRefreshTick() => RefreshIfShown();

    private async Task RefreshAsync(CancellationToken ct)
    {
        var version = Interlocked.Increment(ref _version);
        var entries = await _activity.QueryAsync(CurrentQuery(), ct).ConfigureAwait(true);
        if (version != Volatile.Read(ref _version))
        {
            return;
        }

        var now = _time.GetUtcNow();
        var zone = _time.LocalTimeZone;
        Rows.Clear();
        foreach (var entry in entries)
        {
            Rows.Add(ActivityRowViewModel.From(entry, now, zone));
        }

        LimitText = entries.Count >= RowLimit
            ? "Showing the latest " + DisplayText.Count(RowLimit) + " events. Narrow the filters to see older ones."
            : null;
        EmptyText = entries.Count == 0 ? EmptyMessage : null;
    }

    private void OnPeersChanged(object? sender, EventArgs e) => _ui.Post(ApplyPeers);

    /// <summary>Rebuilds the Device options from the directory, keeping the chosen peer selected (by id).</summary>
    private void ApplyPeers()
    {
        var options = new List<FilterOption<DeviceId?>> { s_allDevices };
        options.AddRange(_peers.Peers.Select(p => new FilterOption<DeviceId?>(p.Peer.Name, p.Peer.Id)));
        if (options.SequenceEqual(DeviceOptions))
        {
            return;
        }

        var chosen = Device.Value;
        DeviceOptions = options;
        Device = options.FirstOrDefault(o => o.Value == chosen) ?? s_allDevices;
    }
}

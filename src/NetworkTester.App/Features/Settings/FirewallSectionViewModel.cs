using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using NetworkTester.Domain.Badges;
using NetworkTester.Engine.Peers;
using NetworkTester.Engine.Platform;

namespace NetworkTester.App.Features.Settings;

/// <summary>
/// Settings › Firewall (Settings.dc.html card 5, FEATURES 2.7.7): who manages the firewall, "Reachable" from the last real
/// inbound contact, the never-adds-rules sentence, the Public hint, Check reachability with its inline result, and the
/// read-only Ports to open (for IT) sheet. Detect-only: nothing here changes a firewall rule.
/// </summary>
public sealed partial class FirewallSectionViewModel : ObservableObject
{
    private const string PublicHintText = "The network is Public: other devices may not reach this one.";

    private readonly IReachabilityService _reachability;
    private readonly Func<Task> _openPortsSheet;
    private readonly ILogger _logger;

    internal FirewallSectionViewModel(IReachabilityService reachability, Func<Task> openPortsSheet, ILogger logger)
    {
        _reachability = reachability;
        _openPortsSheet = openPortsSheet;
        _logger = logger;
        ManagedByText = FirewallStatus.UnknownName;
        ReachableText = string.Empty;
    }

    public string Heading { get; } = "Firewall";

    public string ManagedByLabel { get; } = "Managed by";

    public string ReachableLabel { get; } = "Reachable";

    public string Caption { get; } =
        "Network Tester never adds or changes firewall rules. If other devices cannot reach this one, send the ports list to your IT team. "
        + "When a product such as Symantec Endpoint Protection manages the firewall, it is named here.";

    public string CheckReachabilityLabel { get; } = "Check reachability";

    public string PortsSheetLabel { get; } = "Ports to open (for IT)";

    [ObservableProperty]
    public partial string ManagedByText { get; private set; }

    [ObservableProperty]
    public partial string ReachableText { get; private set; }

    [ObservableProperty]
    public partial Level ReachableLevel { get; private set; }

    /// <summary>"The network is Public: …" while the Public profile is current; null hides it.</summary>
    [ObservableProperty]
    public partial string? PublicHint { get; private set; }

    /// <summary>The last Check reachability result, or "Checking…"; null before the first one.</summary>
    [ObservableProperty]
    public partial string? CheckText { get; private set; }

    [ObservableProperty]
    public partial Level? CheckLevel { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CheckReachabilityCommand))]
    public partial bool CanCheck { get; private set; }

    /// <summary>Why Check reachability is off (its tooltip).</summary>
    [ObservableProperty]
    public partial string? CannotCheckReason { get; private set; }

    internal void ShowFirewall(FirewallStatus status)
    {
        ArgumentNullException.ThrowIfNull(status);
        ManagedByText = status.ManagedBy;
        PublicHint = status.PublicProfileActive ? PublicHintText : null;
    }

    internal void ShowReachability(ReachabilityInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        ReachableText = info.Text;
        ReachableLevel = info.Level;
        CheckText = info.IsChecking ? "Checking…" : info.CheckText;
        CheckLevel = info.IsChecking ? null : info.CheckLevel;
        CanCheck = info.CanCheck && !info.IsChecking;
        CannotCheckReason = info.CannotCheckReason;
    }

    [RelayCommand(CanExecute = nameof(CanCheck))]
    private async Task CheckReachabilityAsync()
    {
        try
        {
            ShowReachability(await _reachability.CheckAsync(CancellationToken.None).ConfigureAwait(true));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            LogCheckFailed(_logger, ex);
            CheckText = "Could not check reachability: " + ex.Message;
            CheckLevel = Level.Red;
        }
    }

    [RelayCommand]
    private Task OpenPortsSheetAsync() => _openPortsSheet();

    [LoggerMessage(Level = LogLevel.Warning, Message = "Settings › Firewall: Check reachability failed")]
    private static partial void LogCheckFailed(ILogger logger, Exception exception);
}

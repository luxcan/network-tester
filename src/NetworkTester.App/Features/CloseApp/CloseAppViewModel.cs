using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using NetworkTester.App.Dialogs;
using NetworkTester.Domain.Formatting;

namespace NetworkTester.App.Features.CloseApp;

/// <summary>"Close Network Tester?" (ui-conventions U-13, CloseApp.dc.html): true = Close anyway, false = Keep open / Esc.</summary>
public sealed partial class CloseAppViewModel : ModalViewModel<bool>
{
    public CloseAppViewModel(ILogger<CloseAppViewModel> logger)
        : base(logger)
    {
        FirstLine = string.Empty;
        SecondLineBefore = string.Empty;
    }

    public override string Title => "Close Network Tester?";

    [ObservableProperty]
    public partial string FirstLine { get; private set; }

    [ObservableProperty]
    public partial string SecondLineBefore { get; private set; }

    public string SecondLineBold { get; } = "Not running (app closed)";

    public string SecondLineAfter { get; } = ", not as a broken link, so no alerts are raised.";

    public string LastLine { get; } = "On a device that other devices test often, leave Network Tester open.";

    protected override bool CancelResult => false;

    /// <summary><paramref name="peerNames"/>: the non-revoked peers, at least one (with none the app closes without asking).</summary>
    public void Initialize(IReadOnlyList<string> peerNames, string thisDeviceName)
    {
        ArgumentNullException.ThrowIfNull(peerNames);
        ArgumentOutOfRangeException.ThrowIfZero(peerNames.Count);
        ArgumentException.ThrowIfNullOrWhiteSpace(thisDeviceName);
        FirstLine = DisplayText.NameList(peerNames) + " can no longer test this device while Network Tester is closed. "
            + "Continuous monitoring to and from " + thisDeviceName + " pauses.";
        SecondLineBefore = "They will see " + thisDeviceName + " as ";
    }

    [RelayCommand]
    private void CloseAnyway() => Close(true);

    [RelayCommand]
    private void KeepOpen() => Close(false);
}

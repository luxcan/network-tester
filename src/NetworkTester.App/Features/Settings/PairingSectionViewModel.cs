using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NetworkTester.App.Features.Pairing;
using NetworkTester.Domain;
using NetworkTester.Domain.Formatting;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Pairing;

namespace NetworkTester.App.Features.Settings;

/// <summary>
/// Settings › Pairing (Settings.dc.html card 2): whether the pairing window is open (with its countdown), the listening
/// line, and Show a code / Enter a code, which open PRP 16's one Pair device modal on that tab (one modal per concept).
/// </summary>
public sealed partial class PairingSectionViewModel : ObservableObject
{
    private readonly Func<PairTab, Task> _openPairDevice;

    internal PairingSectionViewModel(Func<PairTab, Task> openPairDevice)
    {
        _openPairDevice = openPairDevice;
        WindowText = OffText;
        StatusText = string.Empty;
    }

    public string Heading { get; } = "Pairing";

    public string ShowCodeLabel { get; } = "Show a code";

    public string EnterCodeLabel { get; } = "Enter a code";

    public string Caption { get; } = "The same Pair device button is on the Devices tab.";

    /// <summary>"Pairing is off. …" or "Pairing is on: the code expires in 9:42."</summary>
    [ObservableProperty]
    public partial string WindowText { get; private set; }

    /// <summary>"Listening on ports 47200–47201" or "Not listening: fix the ports in This device".</summary>
    [ObservableProperty]
    public partial string StatusText { get; private set; }

    [ObservableProperty]
    public partial bool IsListening { get; private set; }

    internal static string OffText { get; } =
        "Pairing is off. It opens for " + DisplayText.Count((long)NetworkTesterDefaults.PairingCodeLifetime.TotalMinutes)
        + " minutes only when someone shows a code, and closes after " + DisplayText.Count(NetworkTesterDefaults.PairingMaxWrongTries)
        + " wrong tries.";

    internal void Show(PairingWindowState window, ResponderStatus responder, int controlPort, int dataPort, DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(responder);
        var code = window switch
        {
            PairingWindowState.Waiting w => w.Code,
            PairingWindowState.Contact c => c.Code,
            PairingWindowState.WrongTry t => t.Code,
            _ => null,
        };
        var left = code is null ? TimeSpan.Zero : code.ExpiresUtc - nowUtc;
        WindowText = code is null || left <= TimeSpan.Zero
            ? OffText
            : "Pairing is on: the code expires in " + DisplayText.Elapsed(left, longForm: false) + ".";
        IsListening = responder.IsListening;
        var port = responder.Endpoint?.Port ?? controlPort;
        StatusText = responder.IsListening ? "Listening on ports " + DisplayText.PortPair(port, dataPort) : "Not listening: fix the ports in This device";
    }

    [RelayCommand]
    private Task ShowCodeAsync() => _openPairDevice(PairTab.ShowCode);

    [RelayCommand]
    private Task EnterCodeAsync() => _openPairDevice(PairTab.EnterCode);
}

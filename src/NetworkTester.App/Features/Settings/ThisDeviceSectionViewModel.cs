using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NetworkTester.Domain.Badges;
using NetworkTester.Domain.Formatting;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Maintenance;
using NetworkTester.Engine.Platform;

namespace NetworkTester.App.Features.Settings;

/// <summary>
/// Settings › This device (Settings.dc.html card 1): the name, the address other devices use (with the FQDN and local
/// IPv4 suggestions), the interface, the two ports with their inline messages and "Use 47202" links, and the Responder's
/// status line ("exists so that a remote engineer can confirm it's listening over the phone", FEATURES 2.1).
/// </summary>
public sealed partial class ThisDeviceSectionViewModel : ObservableObject
{
    private const string AllInterfacesText = "All interfaces";

    private readonly Action _edited;
    private bool _applying;

    internal ThisDeviceSectionViewModel(Action edited)
    {
        _edited = edited;
        _applying = true;
        DeviceName = string.Empty;
        AdvertisedAddress = string.Empty;
        ControlPortText = string.Empty;
        DataPortText = string.Empty;
        StatusText = string.Empty;
        NameLabel = "Device name";
        SelectedInterface = Interfaces[0];
        _applying = false;
    }

    public string Heading { get; } = "This device";

    /// <summary>"Device name (starts as this PC's name, HQ-PC01; rename if you like)".</summary>
    [ObservableProperty]
    public partial string NameLabel { get; private set; }

    public string AddressLabel { get; } = "Address other devices use (an FQDN is best)";

    public string InterfaceLabel { get; } = "Answer on interface";

    public string ControlPortLabel { get; } = "Control port (TCP)";

    public string DataPortLabel { get; } = "Data port (TCP + UDP)";

    public string Caption { get; } = "Other devices can test this one only while Network Tester is open here.";

    public string SuggestionsLabel { get; } = "Use:";

    [ObservableProperty]
    public partial string DeviceName { get; set; }

    [ObservableProperty]
    public partial string AdvertisedAddress { get; set; }

    public ObservableCollection<InterfaceOption> Interfaces { get; } = [new(null, AllInterfacesText)];

    [ObservableProperty]
    public partial InterfaceOption SelectedInterface { get; set; }

    [ObservableProperty]
    public partial string ControlPortText { get; set; }

    [ObservableProperty]
    public partial string DataPortText { get; set; }

    /// <summary>The address suggestions that differ from what is typed ("hq-pc01.example.lan", "10.1.2.3").</summary>
    public ObservableCollection<string> Suggestions { get; } = [];

    [ObservableProperty]
    public partial bool HasSuggestions { get; private set; }

    [ObservableProperty]
    public partial string? NameError { get; private set; }

    [ObservableProperty]
    public partial string? AddressError { get; private set; }

    /// <summary>The amber FQDN hint: not an error.</summary>
    [ObservableProperty]
    public partial string? AddressHint { get; private set; }

    [ObservableProperty]
    public partial string? InterfaceError { get; private set; }

    [ObservableProperty]
    public partial string? ControlPortError { get; private set; }

    [ObservableProperty]
    public partial string? DataPortError { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UseControlPortText))]
    [NotifyCanExecuteChangedFor(nameof(UseSuggestedControlPortCommand))]
    public partial int? SuggestedControlPort { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UseDataPortText))]
    [NotifyCanExecuteChangedFor(nameof(UseSuggestedDataPortCommand))]
    public partial int? SuggestedDataPort { get; private set; }

    /// <summary>"Use 47202"; null hides the link.</summary>
    public string? UseControlPortText => SuggestedControlPort is { } port ? "Use " + Text(port) : null;

    public string? UseDataPortText => SuggestedDataPort is { } port ? "Use " + Text(port) : null;

    /// <summary>"Responder listening on 10.1.2.3:47200 since 08:02" (green) or why not (red).</summary>
    [ObservableProperty]
    public partial string StatusText { get; private set; }

    [ObservableProperty]
    public partial Level StatusLevel { get; private set; }

    public bool IsNameInvalid => NameError is not null;

    public bool IsAddressInvalid => AddressError is not null;

    public bool IsInterfaceInvalid => InterfaceError is not null;

    public bool IsControlPortInvalid => ControlPortError is not null;

    public bool IsDataPortInvalid => DataPortError is not null;

    /// <summary>The saved values and this PC's interfaces; edits made since are replaced.</summary>
    internal void Apply(LocalDeviceEdit edit, string hostname, IReadOnlyList<LocalAddress> interfaces)
    {
        _applying = true;
        try
        {
            NameLabel = "Device name (starts as this PC's name, " + hostname + "; rename if you like)";
            Interfaces.Clear();
            Interfaces.Add(new InterfaceOption(null, AllInterfacesText));
            foreach (var local in interfaces)
            {
                Interfaces.Add(new InterfaceOption(local.Address.ToString(), local.InterfaceName + " · " + local.Address));
            }

            if (edit.InterfaceAddress is { } chosen && Interfaces.All(i => i.Address != chosen))
            {
                // A saved interface that is gone stays selectable, so its message can name it (§ 5 Field rules).
                Interfaces.Add(new InterfaceOption(chosen, chosen));
            }

            DeviceName = edit.DeviceName;
            AdvertisedAddress = edit.AdvertisedAddress;
            SelectedInterface = Interfaces.First(i => i.Address == edit.InterfaceAddress);
            ControlPortText = edit.ControlPortText;
            DataPortText = edit.DataPortText;
            SuggestedControlPort = null;
            SuggestedDataPort = null;
        }
        finally
        {
            _applying = false;
        }
    }

    internal LocalDeviceEdit WriteTo(LocalDeviceEdit edit) => edit with
    {
        DeviceName = DeviceName,
        AdvertisedAddress = AdvertisedAddress,
        InterfaceAddress = SelectedInterface.Address,
        ControlPortText = ControlPortText,
        DataPortText = DataPortText,
    };

    internal void ShowSuggestions(IReadOnlyList<string> suggestions)
    {
        Suggestions.Clear();
        foreach (var suggestion in suggestions.Where(s => !string.Equals(s, AdvertisedAddress.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            Suggestions.Add(suggestion);
        }

        HasSuggestions = Suggestions.Count > 0;
    }

    /// <summary>Field messages by <see cref="LocalDeviceEdit"/> member; the save-time port messages keep their "Use …" suggestion.</summary>
    internal void ShowErrors(IReadOnlyDictionary<string, string> errors, string? addressHint)
    {
        NameError = errors.GetValueOrDefault(nameof(LocalDeviceEdit.DeviceName));
        AddressError = errors.GetValueOrDefault(nameof(LocalDeviceEdit.AdvertisedAddress));
        AddressHint = AddressError is null ? addressHint : null;
        InterfaceError = errors.GetValueOrDefault(nameof(LocalDeviceEdit.InterfaceAddress));
        ControlPortError = errors.GetValueOrDefault(nameof(LocalDeviceEdit.ControlPortText));
        DataPortError = errors.GetValueOrDefault(nameof(LocalDeviceEdit.DataPortText));
        OnPropertyChanged(nameof(IsNameInvalid));
        OnPropertyChanged(nameof(IsAddressInvalid));
        OnPropertyChanged(nameof(IsInterfaceInvalid));
        OnPropertyChanged(nameof(IsControlPortInvalid));
        OnPropertyChanged(nameof(IsDataPortInvalid));
    }

    internal void ShowSuggestedPorts(int? control, int? data)
    {
        SuggestedControlPort = control;
        SuggestedDataPort = data;
    }

    /// <summary>The status line from the Responder; <paramref name="interfaceAddress"/> names a vanished interface.</summary>
    internal void ShowResponder(ResponderStatus status, string? interfaceAddress, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(status);
        if (status is { IsListening: true, Endpoint: { } endpoint, SinceUtc: { } since })
        {
            StatusText = "Responder listening on " + endpoint + " since " + DisplayText.TimeOfDay(since, zone);
            StatusLevel = Level.Green;
            return;
        }

        var port = status.FailedPort is { } failed ? Text(failed) : null;
        StatusText = status switch
        {
            { Failure: ResponderFailure.PortInUse } when port is not null => "Responder not listening: port " + port + " is in use by another program.",
            { Failure: ResponderFailure.ExcludedRange } when port is not null => "Responder not listening: port " + port + " is reserved by Windows (excluded range).",
            { Failure: ResponderFailure.AddressUnavailable } => "Responder not listening: " + (interfaceAddress ?? "the chosen address") + " is no longer on this PC.",
            _ => "Responder not listening",
        };
        StatusLevel = Level.Red;
    }

    [RelayCommand]
    private void UseSuggestion(string? address)
    {
        if (!string.IsNullOrWhiteSpace(address))
        {
            AdvertisedAddress = address;
        }
    }

    [RelayCommand(CanExecute = nameof(HasSuggestedControlPort))]
    private void UseSuggestedControlPort()
    {
        if (SuggestedControlPort is { } port)
        {
            ControlPortText = Text(port);
        }
    }

    [RelayCommand(CanExecute = nameof(HasSuggestedDataPort))]
    private void UseSuggestedDataPort()
    {
        if (SuggestedDataPort is { } port)
        {
            DataPortText = Text(port);
        }
    }

    private bool HasSuggestedControlPort() => SuggestedControlPort is not null;

    private bool HasSuggestedDataPort() => SuggestedDataPort is not null;

    private static string Text(int port) => port.ToString(CultureInfo.InvariantCulture);

    partial void OnDeviceNameChanged(string value) => Edited();

    partial void OnAdvertisedAddressChanged(string value) => Edited();

    partial void OnSelectedInterfaceChanged(InterfaceOption value) => Edited();

    partial void OnControlPortTextChanged(string value)
    {
        SuggestedControlPort = null;
        Edited();
    }

    partial void OnDataPortTextChanged(string value)
    {
        SuggestedDataPort = null;
        Edited();
    }

    private void Edited()
    {
        if (!_applying)
        {
            _edited();
        }
    }
}

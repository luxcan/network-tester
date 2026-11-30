using CommunityToolkit.Mvvm.ComponentModel;
using NetworkTester.App.Features.RunTest;
using NetworkTester.Domain.Profiles;
using NetworkTester.Engine.Maintenance;

namespace NetworkTester.App.Features.Settings;

/// <summary>
/// Settings › Limits for tests against this device (FEATURES 2.7.2): what this device allows its peers, enforced by this
/// device itself. Numbers are typed text (G10); the messages come from the engine's validator.
/// </summary>
public sealed partial class LimitsSectionViewModel : ObservableObject
{
    private readonly Action _edited;
    private bool _applying;

    internal LimitsSectionViewModel(Action edited)
    {
        _edited = edited;
        _applying = true;
        MaxThroughputText = string.Empty;
        MaxDurationText = string.Empty;
        MaxDurationUnit = DurationUnits[2];
        MaxStreamsText = string.Empty;
        HeavyTestsPerHourText = string.Empty;
        _applying = false;
    }

    public string Heading { get; } = "Limits for tests against this device";

    public string MaxThroughputLabel { get; } = "Max throughput rate";

    /// <summary>The placeholder of a blank rate: it follows each link's speed.</summary>
    public string MaxThroughputPlaceholder { get; } = "Up to the link speed (100 Mbit/s if not set)";

    public string MaxDurationLabel { get; } = "Max duration per direction";

    public string MaxStreamsLabel { get; } = "Max streams";

    public string HeavyTestsPerHourLabel { get; } = "Heavy tests per hour";

    /// <summary>§ 8 Q10: differs from the mockup on purpose (no per-device throughput limit in the MVP).</summary>
    public string Caption { get; } = "This device enforces these limits itself. Each device's link speed and Allow throughput tests are in its Edit.";

    public IReadOnlyList<DurationUnitOption> DurationUnits { get; } =
    [
        new(DurationUnit.Seconds, "seconds"),
        new(DurationUnit.Minutes, "minutes"),
        new(DurationUnit.Hours, "hours"),
    ];

    [ObservableProperty]
    public partial string MaxThroughputText { get; set; }

    [ObservableProperty]
    public partial string MaxDurationText { get; set; }

    [ObservableProperty]
    public partial DurationUnitOption MaxDurationUnit { get; set; }

    [ObservableProperty]
    public partial string MaxStreamsText { get; set; }

    [ObservableProperty]
    public partial string HeavyTestsPerHourText { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMaxThroughputInvalid))]
    public partial string? MaxThroughputError { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMaxDurationInvalid))]
    public partial string? MaxDurationError { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMaxStreamsInvalid))]
    public partial string? MaxStreamsError { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsHeavyTestsPerHourInvalid))]
    public partial string? HeavyTestsPerHourError { get; private set; }

    public bool IsMaxThroughputInvalid => MaxThroughputError is not null;

    public bool IsMaxDurationInvalid => MaxDurationError is not null;

    public bool IsMaxStreamsInvalid => MaxStreamsError is not null;

    public bool IsHeavyTestsPerHourInvalid => HeavyTestsPerHourError is not null;

    internal void Apply(LocalDeviceEdit edit)
    {
        _applying = true;
        try
        {
            MaxThroughputText = edit.MaxThroughputText;
            MaxDurationText = edit.MaxDurationValueText;
            MaxDurationUnit = DurationUnits.First(u => u.Unit == edit.MaxDurationUnit);
            MaxStreamsText = edit.MaxStreamsText;
            HeavyTestsPerHourText = edit.HeavyTestsPerHourText;
        }
        finally
        {
            _applying = false;
        }
    }

    internal LocalDeviceEdit WriteTo(LocalDeviceEdit edit) => edit with
    {
        MaxThroughputText = MaxThroughputText,
        MaxDurationValueText = MaxDurationText,
        MaxDurationUnit = MaxDurationUnit.Unit,
        MaxStreamsText = MaxStreamsText,
        HeavyTestsPerHourText = HeavyTestsPerHourText,
    };

    internal void ShowErrors(IReadOnlyDictionary<string, string> errors)
    {
        MaxThroughputError = errors.GetValueOrDefault(nameof(LocalDeviceEdit.MaxThroughputText));
        MaxDurationError = errors.GetValueOrDefault(nameof(LocalDeviceEdit.MaxDurationValueText));
        MaxStreamsError = errors.GetValueOrDefault(nameof(LocalDeviceEdit.MaxStreamsText));
        HeavyTestsPerHourError = errors.GetValueOrDefault(nameof(LocalDeviceEdit.HeavyTestsPerHourText));
    }

    partial void OnMaxThroughputTextChanged(string value) => Edited();

    partial void OnMaxDurationTextChanged(string value) => Edited();

    partial void OnMaxDurationUnitChanged(DurationUnitOption value) => Edited();

    partial void OnMaxStreamsTextChanged(string value) => Edited();

    partial void OnHeavyTestsPerHourTextChanged(string value) => Edited();

    private void Edited()
    {
        if (!_applying)
        {
            _edited();
        }
    }
}

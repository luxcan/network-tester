using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NetworkTester.Domain.Profiles;

namespace NetworkTester.App.Features.RunTest;

/// <summary>
/// One of the four profile cards (TestModal.dc.html radio group). Checking it (the radio's two-way <see cref="IsSelected"/>
/// or <see cref="PickCommand"/>) asks the modal to select it; a disabled card cannot be picked.
/// </summary>
public sealed partial class ProfileCardViewModel : ObservableObject
{
    private readonly Action<ProfileKind> _pick;

    internal ProfileCardViewModel(ProfileKind profile, string name, string description, string durationText, bool isHeavy, Action<ProfileKind> pick)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        ArgumentException.ThrowIfNullOrWhiteSpace(durationText);
        ArgumentNullException.ThrowIfNull(pick);
        Profile = profile;
        Name = name;
        Description = description;
        DurationText = durationText;
        IsHeavy = isHeavy;
        _pick = pick;
        IsEnabled = true;
    }

    public ProfileKind Profile { get; }

    public string Name { get; }

    public string Description { get; }

    public string DurationText { get; }

    public bool IsHeavy { get; }

    /// <summary>"Quick check, connect time and latency. No load on the link." (the radio's automation name, U-15).</summary>
    public string AutomationName => Name + ", " + Description;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PickCommand))]
    public partial bool IsEnabled { get; set; }

    [RelayCommand(CanExecute = nameof(IsEnabled))]
    private void Pick() => _pick(Profile);

    /// <summary>The radio button was checked by the user: the modal selects this card (and unchecks the others).</summary>
    partial void OnIsSelectedChanged(bool value)
    {
        if (value && IsEnabled)
        {
            _pick(Profile);
        }
    }
}

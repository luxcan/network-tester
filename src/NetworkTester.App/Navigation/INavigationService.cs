using NetworkTester.App.Shell;

namespace NetworkTester.App.Navigation;

/// <summary>
/// Moves the shell between screens (ui-conventions U-11). Screens are view models registered keyed by their
/// <see cref="NavTarget"/> type; a target whose view model is a modal opens through the dialog service. Leaving a screen
/// never stops anything.
/// </summary>
public interface INavigationService
{
    /// <summary>The shown screen's target; null before the first navigation.</summary>
    NavTarget? Current { get; }

    ViewModelBase? CurrentScreen { get; }

    /// <summary>Raised on the UI thread after <see cref="Current"/> changed.</summary>
    event EventHandler? Navigated;

    Task NavigateAsync(NavTarget target, CancellationToken ct = default);
}

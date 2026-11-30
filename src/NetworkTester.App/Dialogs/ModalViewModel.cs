using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using NetworkTester.App.Shell;

namespace NetworkTester.App.Dialogs;

/// <summary>
/// A modal shown in the window's modal host (ui-conventions U-7). The non-generic base is what the shell and the dialog
/// service hold; <see cref="ModalViewModel{TResult}"/> carries the result.
/// </summary>
public abstract partial class ModalViewModel : ViewModelBase
{
    protected ModalViewModel(ILogger logger)
        : base(logger)
    {
        CancelCommand = new RelayCommand(Cancel);
    }

    public abstract string Title { get; }

    /// <summary>Esc, × and the window close are refused while set (a pairing or a revoke in flight).</summary>
    [ObservableProperty]
    public partial bool IsCloseBlocked { get; set; }

    /// <summary>The × button (ModalFrame.CloseCommand).</summary>
    public IRelayCommand CancelCommand { get; }

    /// <summary>Raised once the modal has its result; the dialog service then takes it down.</summary>
    public event EventHandler? Closed;

    /// <summary>×, Esc, or a window close while not blocked.</summary>
    public abstract void Cancel();

    protected void RaiseClosed() => Closed?.Invoke(this, EventArgs.Empty);
}

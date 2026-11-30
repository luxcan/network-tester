using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace NetworkTester.App.Features.EditDevice;

public partial class EditDeviceView : UserControl
{
    public EditDeviceView()
    {
        InitializeComponent();
    }

    /// <summary>Focus plumbing only: the Revoke panel opens with the caret in its confirmation box, so Esc reaches Keep (U-7).</summary>
    private void OnConfirmFieldVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () => ConfirmField.Focus());
        }
    }
}

using System.Windows.Controls;

namespace NetworkTester.App.Controls;

/// <summary>The Export CSV / Copy summary line of a screen; its DataContext is the screen's <c>ExportFeedback</c>.</summary>
public partial class ExportFeedbackView : UserControl
{
    public ExportFeedbackView()
    {
        InitializeComponent();
    }
}

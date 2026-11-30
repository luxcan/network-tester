using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace NetworkTester.App.Infrastructure;

/// <summary>
/// <see cref="IFolderPicker"/> over WPF's <see cref="OpenFolderDialog"/>, owned by the main window. Windows records the
/// chosen folder in its common-dialog MRU (HKCU ComDlg32): the operating system's own residue, not a write by this app
/// (PRP 19 G9).
/// </summary>
public sealed class WpfFolderPicker : IFolderPicker
{
    public string? PickFolder(string? initialFolder)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Choose the folder for CSV exports",
            Multiselect = false,
        };
        if (!string.IsNullOrWhiteSpace(initialFolder) && Directory.Exists(initialFolder))
        {
            dialog.InitialDirectory = initialFolder;
        }

        var owner = Application.Current?.MainWindow;
        var chosen = owner is null ? dialog.ShowDialog() : dialog.ShowDialog(owner);
        return chosen == true ? dialog.FolderName : null;
    }
}

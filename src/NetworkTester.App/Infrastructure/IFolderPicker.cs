namespace NetworkTester.App.Infrastructure;

/// <summary>Asks the user for a folder (the CSV export folder, PRP 19). Null = cancelled.</summary>
public interface IFolderPicker
{
    /// <summary>Shows the folder dialog opened at <paramref name="initialFolder"/> (when it exists).</summary>
    string? PickFolder(string? initialFolder);
}

using System.IO;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Persistence;

namespace NetworkTester.App.Infrastructure;

/// <summary>
/// The CSV export folder (FEATURES 2.9): asked once, remembered in <c>Export.Folder</c>. The first dialog opens at the app's
/// own folder, so pressing Select keeps the export inside the portable folder (PRP 19 § 8 Q4); a remembered folder that
/// no longer exists is asked for again. Exports go only where the user chose (G9).
/// </summary>
public sealed class ExportFolder
{
    private readonly IFolderPicker _picker;
    private readonly ISettingsStore _settings;
    private readonly IAppPaths _paths;

    public ExportFolder(IFolderPicker picker, ISettingsStore settings, IAppPaths paths)
    {
        ArgumentNullException.ThrowIfNull(picker);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(paths);
        _picker = picker;
        _settings = settings;
        _paths = paths;
    }

    /// <summary>
    /// The remembered folder, or (first time, gone, or <paramref name="chooseAgain"/>) the one the user picks now, saved for
    /// next time. Null when the user cancelled the dialog.
    /// </summary>
    public async Task<string?> GetAsync(bool chooseAgain, CancellationToken ct)
    {
        var all = await _settings.GetAllAsync(ct).ConfigureAwait(true);
        var saved = all.TryGetValue(SettingKeys.ExportFolder, out var value) && !string.IsNullOrWhiteSpace(value) ? value : null;
        if (!chooseAgain && saved is not null && Directory.Exists(saved))
        {
            return saved;
        }

        var picked = _picker.PickFolder(saved is not null && Directory.Exists(saved) ? saved : _paths.AppDirectory);
        if (string.IsNullOrWhiteSpace(picked))
        {
            return null;
        }

        await _settings.SetAsync(SettingKeys.ExportFolder, picked, ct).ConfigureAwait(true);
        return picked;
    }
}

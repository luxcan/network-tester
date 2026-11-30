using NetworkTester.App.Infrastructure;
using NetworkTester.App.Tests.Support;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Persistence;
using NetworkTester.Engine.Tests.Support.Fakes;
using NetworkTester.Tests.Shared;

namespace NetworkTester.App.Tests.Infrastructure;

/// <summary>The export folder (FEATURES 2.9, PRP 19 § 8 Q4): asked once, remembered, asked again only when gone or on Change folder….</summary>
public sealed class ExportFolderTests : IDisposable
{
    private readonly SandboxFolder _sandbox = new();
    private readonly FakeFolderPicker _picker = new();
    private readonly InMemorySettingsStore _settings = new();

    [Fact]
    public async Task ExportFolder_FirstTime_OpensAtAppFolderAndSaves()
    {
        var chosen = NewFolder("exports");
        _picker.Answer = chosen;

        var folder = await NewExportFolder().GetAsync(chooseAgain: false, CancellationToken.None);

        folder.Should().Be(chosen);
        _picker.OpenedAt.Should().Equal(_sandbox.AppDirectory);
        _settings.Values[SettingKeys.ExportFolder].Should().Be(chosen);
    }

    [Fact]
    public async Task ExportFolder_SavedFolderDeleted_AsksAgain()
    {
        var gone = NewFolder("gone");
        _settings.Set(SettingKeys.ExportFolder, gone);
        Directory.Delete(gone);
        var chosen = NewFolder("new");
        _picker.Answer = chosen;

        var folder = await NewExportFolder().GetAsync(chooseAgain: false, CancellationToken.None);

        folder.Should().Be(chosen);
        _picker.OpenedAt.Should().Equal(_sandbox.AppDirectory);
        _settings.Values[SettingKeys.ExportFolder].Should().Be(chosen);
    }

    [Fact]
    public async Task ExportFolder_ChooseAgain_OpensAtTheSavedFolder_CancelKeepsIt()
    {
        var saved = NewFolder("saved");
        _settings.Set(SettingKeys.ExportFolder, saved);
        _picker.Answer = null;

        var folder = await NewExportFolder().GetAsync(chooseAgain: true, CancellationToken.None);

        folder.Should().BeNull();
        _picker.OpenedAt.Should().Equal(saved);
        _settings.Values[SettingKeys.ExportFolder].Should().Be(saved);
    }

    public void Dispose() => _sandbox.Dispose();

    private ExportFolder NewExportFolder() => new(_picker, _settings, new AppPaths(_sandbox.AppDirectory));

    private string NewFolder(string name)
    {
        var path = Path.Combine(_sandbox.Root, name);
        Directory.CreateDirectory(path);
        return path;
    }
}

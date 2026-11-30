using Microsoft.Extensions.Logging;
using NetworkTester.Domain.Activity;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Runs;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Persistence;
using NetworkTester.Storage.Logging;
using NetworkTester.Storage.Tests.Support;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Storage.Tests.Portability;

/// <summary>The runtime half of FEATURES 2.8 "no trace": everything Storage writes lands in <c>app\data\</c> (PRP 22 Stage B).</summary>
public sealed class PathContainmentTests
{
    private static readonly string[] s_databaseFiles = ["networktester.db", "networktester.db-wal", "networktester.db-shm"];

    [Fact]
    public void AppPaths_EveryPath_ResolvesInsideAppDirectory()
    {
        using var sandbox = new SandboxFolder();
        var paths = new AppPaths(sandbox.AppDirectory);
        var inside = Path.GetFullPath(paths.AppDirectory) + Path.DirectorySeparatorChar;

        string[] composed = [paths.DataDirectory, paths.DatabasePath, paths.IdentityKeyPath, paths.StartupErrorPath];

        composed.Select(Path.GetFullPath).Should().OnlyContain(path => path.StartsWith(inside, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Initialize_AndLog_WritesOnlyInsideDataFolder()
    {
        using var database = await TestDatabase.CreateAsync();
        var logger = database.Get<DbLoggerProvider>().CreateLogger("NetworkTester.Engine.Hosting");
        for (var i = 0; i < 1_000; i++)
        {
            logger.Log(LogLevel.Information, new EventId(i), i, null, (state, _) => "row " + state);
        }

        await database.Get<ISettingsStore>().SetAsync(SettingKeys.DeviceName, "HQ", CancellationToken.None);
        await database.FlushLogsAsync();

        (await database.ScalarAsync<long>("SELECT COUNT(*) FROM \"Logs\"")).Should().Be(1_000);
        AssertOnlyDatabaseFiles(database.Sandbox);
    }

    [Fact]
    public async Task StorageLifecycle_EverythingWritten_IsInsideTheAppFolder()
    {
        using var database = await TestDatabase.CreateAsync();
        var peer = DeviceId.New();
        var t0 = TestTimes.Start;
        var run = TestRuns.Full();
        await database.Get<IDeviceStore>().SaveLocalAsync(new LocalDevice(DeviceId.New(), "HQ", "hq.example.lan", "10.20.0.1:47200", null, 47200, 47201), CancellationToken.None);
        await database.Get<IDeviceStore>().SaveLinkSettingsAsync(LinkSettings.DefaultFor(peer), CancellationToken.None);
        await database.Get<IRunStore>().CreateAsync(run, CancellationToken.None);
        await database.Get<IRunStore>().AppendChunkAsync(TestRuns.Chunk(run.Id, SampleChunkKind.Echo, 0, t0, 1, 2, 3), CancellationToken.None);
        await database.Get<IRollupStore>().AppendAsync(TestRollups.Minute(peer, t0.AddDays(-40), 1_000, 2_000), CancellationToken.None);
        await database.Get<IGapStore>().OpenAsync(new Gap(0, peer, GapKind.Outage, t0, null, null), CancellationToken.None);
        await database.Get<ITimelineNoteStore>().AddAsync(new TimelineNote(0, peer, t0, null, "Router swap", "a.lee"), CancellationToken.None);
        await database.Get<IActivityLog>().AppendAsync(
            new ActivityEntry(0, t0, ActivityKind.Test, "Quick check", "HQ → Branch-02", "a.lee", "30 s", null, "Completed", OutcomeTone.Normal, run.Id, peer),
            CancellationToken.None);
        await database.Get<ISettingsStore>().SetAsync(SettingKeys.ExportFolder, string.Empty, CancellationToken.None);
        database.Get<DbLoggerProvider>().CreateLogger("NetworkTester.Engine.Runs")
            .Log(LogLevel.Warning, default, "a warning", null, (state, _) => state);
        await database.Get<IStorageMaintenance>().RunRetentionAsync(CancellationToken.None);
        await database.Get<IStorageMaintenance>().GetUsageAsync(CancellationToken.None);
        await database.FlushLogsAsync();

        AssertOnlyDatabaseFiles(database.Sandbox);
    }

    private static void AssertOnlyDatabaseFiles(SandboxFolder sandbox)
    {
        sandbox.FilesOutsideAppDirectory().Should().BeEmpty();
        var files = sandbox.AllFiles();
        files.Should().Contain(Path.Combine("data", "networktester.db"));
        files.Should().OnlyContain(file => s_databaseFiles.Select(name => Path.Combine("data", name)).Contains(file));
    }
}

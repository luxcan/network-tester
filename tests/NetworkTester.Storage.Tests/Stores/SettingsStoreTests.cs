using NetworkTester.Engine.Persistence;
using NetworkTester.Storage.Tests.Support;

namespace NetworkTester.Storage.Tests.Stores;

public sealed class SettingsStoreTests
{
    [Fact]
    public async Task SettingsStore_SetTwice_LastWins()
    {
        using var database = await TestDatabase.CreateAsync();
        var store = database.Get<ISettingsStore>();

        await store.SetAsync(SettingKeys.DeviceName, "HQ", CancellationToken.None);
        await store.SetAsync(SettingKeys.DeviceName, "Branch-02", CancellationToken.None);
        await store.SetAsync(SettingKeys.PortsControl, "47200", CancellationToken.None);

        var all = await store.GetAllAsync(CancellationToken.None);
        all.Should().HaveCount(2);
        all[SettingKeys.DeviceName].Should().Be("Branch-02");
    }
}

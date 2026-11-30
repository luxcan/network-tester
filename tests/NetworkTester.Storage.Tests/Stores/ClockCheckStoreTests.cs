using NetworkTester.Domain.Clock;
using NetworkTester.Engine.Persistence;
using NetworkTester.Storage.Tests.Support;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Storage.Tests.Stores;

public sealed class ClockCheckStoreTests
{
    [Fact]
    public async Task ClockCheckStore_AppendThenLatest_RoundTripsMicroseconds()
    {
        using var database = await TestDatabase.CreateAsync();
        var store = database.Get<IClockCheckStore>();
        await store.AppendAsync(new SntpMeasurement("time.example.lan", -1.2, 2.0, TestTimes.Start), CancellationToken.None);

        await store.AppendAsync(new SntpMeasurement("time.example.lan", 0.3, 0.5, TestTimes.Start.AddMinutes(15)), CancellationToken.None);
        var latest = await store.LatestAsync(CancellationToken.None);

        latest.Should().Be(new SntpMeasurement("time.example.lan", 0.3, 0.5, TestTimes.Start.AddMinutes(15)));
        (await database.ScalarAsync<long>("SELECT OffsetUs FROM ClockChecks ORDER BY AtUtcTicks DESC LIMIT 1")).Should().Be(300);
        (await database.ScalarAsync<long>("SELECT BoundUs FROM ClockChecks ORDER BY AtUtcTicks DESC LIMIT 1")).Should().Be(500);
    }

    [Fact]
    public async Task ClockCheckStore_Empty_LatestIsNull()
    {
        using var database = await TestDatabase.CreateAsync();

        (await database.Get<IClockCheckStore>().LatestAsync(CancellationToken.None)).Should().BeNull();
    }

    [Fact]
    public async Task ClockCheckStore_NonFiniteOffset_Refused()
    {
        using var database = await TestDatabase.CreateAsync();

        var act = () => database.Get<IClockCheckStore>().AppendAsync(new SntpMeasurement("time.example.lan", double.NaN, 0.5, TestTimes.Start), CancellationToken.None);

        await act.Should().ThrowAsync<ArgumentOutOfRangeException>();
    }
}

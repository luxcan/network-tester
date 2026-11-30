using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Persistence;
using NetworkTester.Storage.Tests.Support;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Storage.Tests.Stores;

public sealed class TimelineNoteStoreTests
{
    [Fact]
    public async Task TimelineNoteStore_AddThenList_InRange()
    {
        using var database = await TestDatabase.CreateAsync();
        var store = database.Get<ITimelineNoteStore>();
        var peer = DeviceId.New();
        var t0 = TestTimes.Start;
        var id = await store.AddAsync(new TimelineNote(0, peer, t0.AddMinutes(10), t0.AddMinutes(40), "ISP maintenance window", "a.lee"), CancellationToken.None);
        await store.AddAsync(new TimelineNote(0, peer, t0.AddHours(2), null, "Later", "a.lee"), CancellationToken.None);

        var listed = await store.ListAsync(peer, t0, t0.AddHours(1), CancellationToken.None);

        listed.Should().Equal(new TimelineNote(id, peer, t0.AddMinutes(10), t0.AddMinutes(40), "ISP maintenance window", "a.lee"));
    }

    [Fact]
    public async Task TimelineNoteStore_Update_ThenList_ReturnsEdited()
    {
        using var database = await TestDatabase.CreateAsync();
        var store = database.Get<ITimelineNoteStore>();
        var peer = DeviceId.New();
        var t0 = TestTimes.Start;
        var id = await store.AddAsync(new TimelineNote(0, peer, t0, null, "Router swap", "a.lee"), CancellationToken.None);

        await store.UpdateAsync(new TimelineNote(id, peer, t0, t0.AddMinutes(30), "Router swap at Branch-02", "r.singh"), CancellationToken.None);

        var listed = await store.ListAsync(peer, t0, t0.AddHours(1), CancellationToken.None);
        listed.Should().Equal(new TimelineNote(id, peer, t0, t0.AddMinutes(30), "Router swap at Branch-02", "a.lee"));
    }

    [Fact]
    public async Task TimelineNoteStore_Delete_ThenList_IsGone()
    {
        using var database = await TestDatabase.CreateAsync();
        var store = database.Get<ITimelineNoteStore>();
        var peer = DeviceId.New();
        var id = await store.AddAsync(new TimelineNote(0, peer, TestTimes.Start, null, "Note", "a.lee"), CancellationToken.None);

        await store.DeleteAsync(id, CancellationToken.None);

        (await store.ListAsync(peer, TestTimes.Start, TestTimes.Start.AddHours(1), CancellationToken.None)).Should().BeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task TimelineNoteStore_BlankText_Throws(string text)
    {
        using var database = await TestDatabase.CreateAsync();

        var act = () => database.Get<ITimelineNoteStore>().AddAsync(
            new TimelineNote(0, DeviceId.New(), TestTimes.Start, null, text, "a.lee"), CancellationToken.None);

        await act.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task TimelineNoteStore_TextOver500Characters_Throws()
    {
        using var database = await TestDatabase.CreateAsync();

        var act = () => database.Get<ITimelineNoteStore>().AddAsync(
            new TimelineNote(0, DeviceId.New(), TestTimes.Start, null, new string('x', TimelineNote.MaxTextLength + 1), "a.lee"),
            CancellationToken.None);

        await act.Should().ThrowAsync<ArgumentException>();
    }
}

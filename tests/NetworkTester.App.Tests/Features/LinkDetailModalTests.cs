using Microsoft.Extensions.Logging.Abstractions;
using NetworkTester.App.Features.LinkDetail;
using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Persistence;
using NetworkTester.Engine.Tests.Support.Fakes;
using NetworkTester.Tests.Shared;

namespace NetworkTester.App.Tests.Features;

/// <summary>Link detail's two modals (PRP 19 § 5): Custom range and Timeline note (one modal adds and edits, § 8 Q2).</summary>
public sealed class LinkDetailModalTests
{
    private static readonly DeviceId s_peer = new(Guid.Parse("3f2b8c1e-5d4a-4e7f-9a1b-2c3d4e5f6a7b"));

    private readonly InMemoryTimelineNoteStore _notes = new();

    [Fact]
    public void CustomRangeViewModel_StartAfterEnd_ShowsError_ShowDisabled()
    {
        var modal = NewRange();
        modal.Initialize(TestTimes.Start.AddHours(-1), TestTimes.Start);
        modal.ShowCommand.CanExecute(null).Should().BeTrue("the range shown is valid");
        modal.Title.Should().Be("Custom range");

        modal.FromText = "2026-01-15 10:00";
        modal.ToText = "2026-01-15 09:00";

        modal.ToError.Should().Be("The start must be before the end.");
        modal.IsToInvalid.Should().BeTrue();
        modal.FromError.Should().BeNull();
        modal.ShowCommand.CanExecute(null).Should().BeFalse();
    }

    [Theory]
    [InlineData("28/11/2026 09:00", "Enter a date and time like 2026-11-28 09:00.")]
    [InlineData("", "Enter a date and time like 2026-11-28 09:00.")]
    [InlineData("2023-01-01 09:00", "History goes back 2 years.")]
    public void CustomRangeViewModel_BadStart_ShowsExactMessage(string from, string message)
    {
        var modal = NewRange();
        modal.Initialize(TestTimes.Start.AddHours(-1), TestTimes.Start);

        modal.FromText = from;

        modal.FromError.Should().Be(message);
        modal.ShowCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task CustomRangeViewModel_Show_AnswersTheUtcRange()
    {
        var modal = NewRange();
        modal.Initialize(TestTimes.Start.AddHours(-1), TestTimes.Start);
        modal.FromText = "2026-01-14 09:00";
        modal.ToText = "2026-01-14 10:30";

        modal.ShowCommand.Execute(null);

        (await modal.Completion).Should().Be(new HistoryWindow(
            new DateTimeOffset(2026, 1, 14, 9, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 1, 14, 10, 30, 0, TimeSpan.Zero)));
    }

    [Fact]
    public async Task TimelineNoteViewModel_Save_AddsNoteThroughStore()
    {
        var modal = NewNote();
        modal.Initialize(s_peer, TestTimes.Start);
        modal.Title.Should().Be("Timeline note");
        modal.SaveLabel.Should().Be("Save note");
        modal.UntilLabel.Should().Be("Until (optional)");
        modal.SaveCommand.CanExecute(null).Should().BeFalse("a note needs text");

        modal.NoteText = "  Carrier maintenance ";
        modal.UntilText = "2026-01-15 10:00";
        await modal.SaveCommand.ExecuteAsync(null);

        (await modal.Completion).Should().BeTrue();
        var stored = (await _notes.ListAsync(s_peer, DateTimeOffset.MinValue, DateTimeOffset.MaxValue, CancellationToken.None)).Should().ContainSingle().Subject;
        stored.Text.Should().Be("Carrier maintenance");
        stored.AtUtc.Should().Be(new DateTimeOffset(2026, 1, 15, 9, 12, 0, TimeSpan.Zero));
        stored.EndUtc.Should().Be(new DateTimeOffset(2026, 1, 15, 10, 0, 0, TimeSpan.Zero));
        stored.CreatedBy.Should().Be(new FakeLocalSystemInfo().UserName);
    }

    [Fact]
    public void TimelineNoteViewModel_TooLongOrBadUntil_ShowsExactMessages()
    {
        var modal = NewNote();
        modal.Initialize(s_peer, TestTimes.Start);

        modal.NoteText = new string('x', TimelineNote.MaxTextLength + 1);
        modal.UntilText = "2026-01-15 08:00";

        modal.NoteTextError.Should().Be("Enter a note of up to 500 characters.");
        modal.UntilError.Should().Be("The start must be before the end.");
        modal.SaveCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task TimelineNoteViewModel_OpenExisting_SavesThroughUpdate()
    {
        var id = await _notes.AddAsync(new TimelineNote(0, s_peer, TestTimes.Start, null, "Router swap", "r.singh"), CancellationToken.None);
        var existing = (await _notes.ListAsync(s_peer, DateTimeOffset.MinValue, DateTimeOffset.MaxValue, CancellationToken.None)).Single();
        var modal = NewNote();

        modal.Initialize(existing);
        modal.IsEditing.Should().BeTrue();
        modal.NoteText = "Router swap at the branch";
        await modal.SaveCommand.ExecuteAsync(null);

        var notes = await _notes.ListAsync(s_peer, DateTimeOffset.MinValue, DateTimeOffset.MaxValue, CancellationToken.None);
        notes.Should().ContainSingle("the same note is updated, never a second one added");
        notes[0].Id.Should().Be(id);
        notes[0].Text.Should().Be("Router swap at the branch");
        notes[0].CreatedBy.Should().Be("r.singh");
    }

    [Fact]
    public async Task TimelineNoteViewModel_OpenExisting_DeleteRemovesNote()
    {
        await _notes.AddAsync(new TimelineNote(0, s_peer, TestTimes.Start, null, "Router swap", "a.lee"), CancellationToken.None);
        var existing = (await _notes.ListAsync(s_peer, DateTimeOffset.MinValue, DateTimeOffset.MaxValue, CancellationToken.None)).Single();
        var modal = NewNote();
        modal.Initialize(existing);

        modal.ConfirmDeleteCommand.CanExecute(null).Should().BeFalse("only after the in-modal confirm");
        modal.StartDeleteCommand.Execute(null);
        modal.IsDeleteConfirmOpen.Should().BeTrue();
        modal.SaveCommand.CanExecute(null).Should().BeFalse();
        await modal.ConfirmDeleteCommand.ExecuteAsync(null);

        (await modal.Completion).Should().BeTrue();
        (await _notes.ListAsync(s_peer, DateTimeOffset.MinValue, DateTimeOffset.MaxValue, CancellationToken.None)).Should().BeEmpty();
    }

    [Fact]
    public void TimelineNoteViewModel_AddMode_OffersNoDelete()
    {
        var modal = NewNote();
        modal.Initialize(s_peer, TestTimes.Start);

        modal.StartDeleteCommand.Execute(null);

        modal.IsEditing.Should().BeFalse();
        modal.IsDeleteConfirmOpen.Should().BeFalse();
    }

    private static CustomRangeViewModel NewRange() => new(Time(), NullLogger<CustomRangeViewModel>.Instance);

    private TimelineNoteViewModel NewNote() => new(_notes, new FakeLocalSystemInfo(), Time(), NullLogger<TimelineNoteViewModel>.Instance);

    private static Microsoft.Extensions.Time.Testing.FakeTimeProvider Time()
    {
        var time = TestTimes.NewFakeTime();
        time.SetLocalTimeZone(TimeZoneInfo.Utc);
        return time;
    }
}

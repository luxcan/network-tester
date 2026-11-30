using NetworkTester.Engine.Persistence;

namespace NetworkTester.App.Features.LinkDetail;

/// <summary>A timeline note in range, under the chart: "08:57 Carrier maintenance" opens it in the note modal to edit (PRP 19 § 8 Q2).</summary>
public sealed record NoteRowViewModel(TimelineNote Note, string Text);

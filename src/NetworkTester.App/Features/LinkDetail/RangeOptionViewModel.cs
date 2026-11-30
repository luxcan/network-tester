using CommunityToolkit.Mvvm.ComponentModel;

namespace NetworkTester.App.Features.LinkDetail;

/// <summary>One segment of the range picker: "1 h", "24 h", "7 d", "30 d", "Custom…"; the screen keeps exactly one selected.</summary>
public sealed partial class RangeOptionViewModel(HistoryRange range, string text) : ObservableObject
{
    public HistoryRange Range { get; } = range;

    public string Text { get; } = text;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    /// <summary>Re-sends <see cref="IsSelected"/> so a segment the user clicked but the screen did not take (Custom… cancelled) un-checks.</summary>
    internal void Refresh() => OnPropertyChanged(nameof(IsSelected));
}

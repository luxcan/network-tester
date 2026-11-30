namespace NetworkTester.App.Tests.Support.Scanning;

/// <summary>A data-context type for the XAML scanner self-tests (never instantiated: the scanner reads it by reflection).</summary>
internal sealed class ScannerSampleModel
{
    public string Title { get; set; } = string.Empty;

    public IReadOnlyList<ScannerSampleItem> Items { get; set; } = [];
}

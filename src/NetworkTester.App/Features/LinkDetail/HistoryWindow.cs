namespace NetworkTester.App.Features.LinkDetail;

/// <summary>A history range in UTC, [from, to): what the Custom range modal answers.</summary>
public sealed record HistoryWindow(DateTimeOffset FromUtc, DateTimeOffset ToUtc);

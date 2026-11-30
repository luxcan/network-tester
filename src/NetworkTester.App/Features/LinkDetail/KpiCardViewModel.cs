namespace NetworkTester.App.Features.LinkDetail;

/// <summary>
/// One of Link detail's five KPI cards (LinkDetail.dc.html): a title, a big value (null for the two-line cards), a sub line,
/// a second line, and the tooltip a gated value carries ("Too few samples for p99").
/// </summary>
public sealed record KpiCardViewModel(string Title, string? Value, string? SubLine, string? SecondLine, string? ToolTip)
{
    public bool HasValue => Value is not null;
}

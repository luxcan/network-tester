namespace NetworkTester.Engine.Clock;

/// <summary>One SNTP check against a server; the seam tests replace (<see cref="SntpClient"/> in production).</summary>
internal interface ISntpQuery
{
    Task<SntpQueryResult> QueryAsync(string server, CancellationToken ct);
}

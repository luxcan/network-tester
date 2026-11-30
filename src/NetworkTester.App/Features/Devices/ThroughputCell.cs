namespace NetworkTester.App.Features.Devices;

/// <summary>Last throughput: "482 / 471 Mbit/s" over "today 09:12"; muted when the row is not Up, the grey of "—" when there is none.</summary>
internal sealed record ThroughputCell(string Text, string? When, bool IsMissing, bool IsMuted);

namespace NetworkTester.App.Features.Devices;

/// <summary>The Version cell: "0.9.2" over "older than HQ", both amber when <see cref="IsOlder"/>.</summary>
internal sealed record VersionCell(string Text, string? Note, bool IsOlder);

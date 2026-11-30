namespace NetworkTester.App.Features.Devices;

/// <summary>The Address cell: "branch02.example.lan" over "10.20.0.5" / "via NAT · tests run from HQ" / "address changed 09:14 (was 10.1.2.3)".</summary>
internal sealed record AddressCell(string Primary, string? Secondary);

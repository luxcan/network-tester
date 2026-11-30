namespace NetworkTester.Storage.Entities;

/// <summary>A row of <c>ClockChecks</c> (an SNTP measurement). Written by PRP 12's ClockCheckStore.</summary>
public sealed class ClockCheckEntity
{
    public long Id { get; set; }

    public long AtUtcTicks { get; set; }

    public string Server { get; set; } = string.Empty;

    public long OffsetUs { get; set; }

    public long BoundUs { get; set; }
}

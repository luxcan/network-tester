using System.Diagnostics.CodeAnalysis;
using NetworkTester.Domain.Latency;

namespace NetworkTester.Storage.Entities;

/// <summary>A row of <c>Rollups</c>: one minute, or one hour after down-sampling (<see cref="Resolution"/>).</summary>
public sealed class RollupEntity
{
    public Guid PeerId { get; set; }

    public long MinuteUtcTicks { get; set; }

    public int Sent { get; set; }

    public int Received { get; set; }

    public int? LostForward { get; set; }

    public int? LostReverse { get; set; }

    public long? MinUs { get; set; }

    /// <summary><c>LogHistogram.ToBytes()</c> in µs: hourly percentiles come from merged histograms (M-2.2).</summary>
    [SuppressMessage("Performance", "CA1819:Properties should not return arrays", Justification = "A BLOB column.")]
    public byte[] Histogram { get; set; } = [];

    public long? JitterMeanUs { get; set; }

    public int LongestGapMs { get; set; }

    public bool UnderLoad { get; set; }

    public string? Label { get; set; }

    public RollupResolution Resolution { get; set; }
}

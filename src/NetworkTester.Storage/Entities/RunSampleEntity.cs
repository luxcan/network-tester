using System.Diagnostics.CodeAnalysis;
using NetworkTester.Domain.Runs;

namespace NetworkTester.Storage.Entities;

/// <summary>A row of <c>RunSamples</c>: one opaque chunk (an hour at most). No FK to Runs (PRP 05 § 8 Q3).</summary>
public sealed class RunSampleEntity
{
    public Guid RunId { get; set; }

    public SampleChunkKind Kind { get; set; }

    public int ChunkIndex { get; set; }

    public long StartUtcTicks { get; set; }

    public long EndUtcTicks { get; set; }

    public int Count { get; set; }

    [SuppressMessage("Performance", "CA1819:Properties should not return arrays", Justification = "A BLOB column.")]
    public byte[] Payload { get; set; } = [];
}

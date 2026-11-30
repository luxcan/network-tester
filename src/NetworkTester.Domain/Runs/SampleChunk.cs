namespace NetworkTester.Domain.Runs;

/// <summary>One stored block of raw samples (an hour at most); the payload is opaque, encoded by the Engine (PRP 08).</summary>
public sealed record SampleChunk(
    RunId RunId,
    SampleChunkKind Kind,
    int ChunkIndex,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    int Count,
    byte[] Payload);

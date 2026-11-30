namespace NetworkTester.Domain.Latency;

/// <summary>Which kind of row a <see cref="MinuteRollup"/> is: the Rollups table holds both (PRP 05).</summary>
public enum RollupResolution
{
    Minute,
    Hour,
}

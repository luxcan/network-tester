namespace NetworkTester.Engine.HostMetrics;

/// <summary>Cumulative test bytes in and out at one moment (<see cref="TestTrafficMeter.Snapshot"/>).</summary>
public readonly record struct TestTrafficSnapshot(long BytesIn, long BytesOut)
{
    /// <summary>The bytes moved between <paramref name="earlier"/> and this snapshot.</summary>
    public TestTrafficSnapshot Since(TestTrafficSnapshot earlier) => new(BytesIn - earlier.BytesIn, BytesOut - earlier.BytesOut);
}

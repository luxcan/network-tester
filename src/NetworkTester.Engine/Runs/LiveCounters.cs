namespace NetworkTester.Engine.Runs;

/// <summary>Running echo counts for the live view.</summary>
public sealed record LiveCounters(long Sent, long Received, long Lost, long Late, long Duplicates, long InFlight);

namespace NetworkTester.Engine.Platform;

/// <summary>An inclusive port range.</summary>
public sealed record PortRange(int Start, int End, bool IsUdp);

namespace NetworkTester.Engine.SelfTest;

/// <summary>One network card that is up, with its nominal speed (0 = unknown), as the self-test reports it (M-21).</summary>
public sealed record NicSpeed(string Name, long SpeedBps);

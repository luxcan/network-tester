namespace NetworkTester.Engine.Platform;

/// <summary>Keeps the OS from throttling the measurement (PRP 09 G12): EcoQoS / power throttling off.</summary>
public interface IProcessTimingPolicy
{
    /// <summary>The whole process (once per run is enough; repeated calls are cheap and harmless).</summary>
    void OptOutOfPowerThrottling();

    /// <summary>The calling thread: called first thing on every dedicated measurement thread (gap C-G4).</summary>
    void OptOutCurrentThread();
}

namespace NetworkTester.Engine.Platform;

/// <summary>Keeps the PC from sleeping while a run measures (FEATURES 2.3.0).</summary>
public interface IKeepAwake
{
    /// <summary>
    /// PowerCreateRequest + PowerSetRequest(PowerRequestSystemRequired); equivalent of
    /// SetThreadExecutionState(ES_SYSTEM_REQUIRED), thread-independent (PRP 09 G9). Dispose releases it.
    /// </summary>
    IDisposable Acquire(string reason);
}

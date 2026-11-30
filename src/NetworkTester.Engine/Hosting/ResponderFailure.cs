namespace NetworkTester.Engine.Hosting;

/// <summary>Why the control port could not be bound (PRP 08 G1).</summary>
public enum ResponderFailure
{
    PortInUse,
    ExcludedRange,
    AddressUnavailable,
}

namespace NetworkTester.Engine.Hosting;

/// <summary>The result of a bind check (PRP 08 G1).</summary>
internal enum PortCheck
{
    Ok,
    PortInUse,
    ExcludedRange,
    AddressUnavailable,
}

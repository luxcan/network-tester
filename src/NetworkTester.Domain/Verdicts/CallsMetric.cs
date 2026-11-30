namespace NetworkTester.Domain.Verdicts;

/// <summary>The Calls verdict's metrics in the order M-15 checks them. Explicit values: stored with runs.</summary>
public enum CallsMetric
{
    Loss = 1,
    Gap = 2,
    RttP95 = 3,
    Pdv = 4,
    ForwardJitter = 5,
    ReverseJitter = 6,
}

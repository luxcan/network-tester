namespace NetworkTester.Domain.Verdicts;

/// <summary>Latency increase under load (M-13.1): under 30 ms Good, 30–200 ms Fair, over 200 ms Poor.</summary>
public enum BufferbloatGrade
{
    Good,
    Fair,
    Poor,
}

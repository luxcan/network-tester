namespace NetworkTester.Domain.Formatting;

/// <summary>Half-up rounding, the rule the mockups' <c>Math.round</c> uses (PRP 02 G2).</summary>
internal static class Rounding
{
    public static double HalfUp(double value, int digits = 0) =>
        Math.Round(value, digits, MidpointRounding.AwayFromZero);
}

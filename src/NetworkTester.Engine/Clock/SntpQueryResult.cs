using NetworkTester.Domain.Clock;

namespace NetworkTester.Engine.Clock;

/// <summary>An SNTP check: exactly one of <see cref="Measurement"/> and <see cref="FailureText"/> is set.</summary>
public sealed record SntpQueryResult
{
    public SntpQueryResult(SntpMeasurement? measurement, string? failureText)
    {
        if ((measurement is null) == string.IsNullOrWhiteSpace(failureText))
        {
            throw new ArgumentException("Exactly one of a measurement and a failure text is set.", nameof(failureText));
        }

        Measurement = measurement;
        FailureText = failureText;
    }

    public SntpMeasurement? Measurement { get; }

    public string? FailureText { get; }

    public static SntpQueryResult Failed(string text) => new(null, text);
}

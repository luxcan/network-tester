using NetworkTester.Domain.Validation;

namespace NetworkTester.Domain.Profiles;

/// <summary>
/// The validator's verdict on the Run test modal: field messages, whether Start is on, the footer line, the typed
/// values that parsed and the load box for heavy profiles.
/// </summary>
public sealed record RunTestValidation(
    IReadOnlyList<ValidationMessage> Errors,
    bool CanStart,
    string FooterHint,
    TimeSpan? LatencyDuration,
    int? RateMbps,
    TimeSpan? DurationPerDirection,
    LoadBox? LoadBox)
{
    /// <summary>The message under <paramref name="field"/>, or null.</summary>
    public string? ErrorFor(string field)
    {
        ArgumentNullException.ThrowIfNull(field);
        return Errors.FirstOrDefault(error => error.Field == field)?.Text;
    }
}

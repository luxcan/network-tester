using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Formatting;
using NetworkTester.Domain.Validation;

namespace NetworkTester.Domain.Profiles;

/// <summary>
/// The ONE Run test validator (FEATURES 2.3): the modal calls <see cref="Validate(RunTestInput, LinkSettings, string, string, string?)"/>
/// on every change, the engine calls <see cref="Validate(RunRequest, LinkSettings)"/> before planning. Both use the
/// same ranges and the same messages as the TestModal mockup's <c>renderVals()</c>.
/// </summary>
public static class RunTestValidator
{
    public const string LatencyField = "Latency";
    public const string RateField = "Rate";
    public const string DurationPerDirectionField = "DurationPerDirection";

    /// <summary>The phrase after "Start is off: " while the peer runs a heavy test.</summary>
    public const string HeavyBusyReason = "the device is busy with a heavy test";

    /// <summary>The phrase after "Start is off: " while the peer's app is closed.</summary>
    public const string AppClosedReason = "the other app is closed";

    private const string LatencyRangeMessage = "Enter 1 minute to 24 hours.";
    /// <summary>The duration-each-way range message; Settings › Limits words its limit the same way (PRP 20).</summary>
    public const string DurationPerDirectionRangeMessage = "Enter 5 seconds to 1 hour.";
    private const string StartIsOffPrefix = "Start is off: ";
    private const string FixFooter = "Fix the rate or duration above to start";
    private const string TickFooter = "Tick the confirmation above to start";
    private const int SecondsPerMinute = 60;
    private const int SecondsPerHour = 3600;

    public static RunTestValidation Validate(
        RunTestInput input, LinkSettings link, string localName, string peerName, string? startOffReason)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(link);
        ArgumentException.ThrowIfNullOrWhiteSpace(localName);
        ArgumentException.ThrowIfNullOrWhiteSpace(peerName);
        RequireUserProfile(input.Profile);

        var heavy = UsesLoad(input.Profile);
        var errors = new List<ValidationMessage>();

        TimeSpan? latency = null;
        var latencyBad = false;
        if (UsesLatencyDuration(input.Profile))
        {
            if (TypedNumber.TryParse(input.LatencyText, out var value)
                && IsLatencySeconds(value * SecondsIn(input.LatencyUnit)))
            {
                var minutes = Rounding.HalfUp(value * SecondsIn(input.LatencyUnit) / SecondsPerMinute);
                latency = TimeSpan.FromMinutes(minutes);
            }
            else
            {
                latencyBad = true;
                errors.Add(new(LatencyField, LatencyRangeMessage));
            }
        }

        int? rate = null;
        TimeSpan? perDirection = null;
        var loadBad = false;
        if (heavy)
        {
            if (TypedNumber.TryParse(input.RateText, out var value) && IsRateMbps(value, link))
            {
                rate = (int)Rounding.HalfUp(value);
            }
            else
            {
                loadBad = true;
                errors.Add(new(RateField, RateRangeMessage(link)));
            }

            if (TypedNumber.TryParse(input.DurationPerDirectionText, out var amount)
                && IsDurationPerDirectionSeconds(amount * SecondsIn(input.DurationPerDirectionUnit)))
            {
                perDirection = TimeSpan.FromSeconds(Rounding.HalfUp(amount * SecondsIn(input.DurationPerDirectionUnit)));
            }
            else
            {
                loadBad = true;
                errors.Add(new(DurationPerDirectionField, DurationPerDirectionRangeMessage));
            }
        }

        var loadBox = rate is { } validRate
            ? LoadBoxBuilder.Build(
                validRate,
                perDirection ?? NetworkTesterDefaults.ThroughputDefaultDurationPerDirection,
                link,
                localName,
                peerName)
            : null;

        var canStart = startOffReason is null && errors.Count == 0 && (!heavy || input.Acknowledged);

        string footer;
        if (startOffReason is not null)
        {
            footer = StartIsOffPrefix + startOffReason;
        }
        else if ((heavy && loadBad) || latencyBad)
        {
            footer = FixFooter;
        }
        else if (heavy && !input.Acknowledged)
        {
            footer = TickFooter;
        }
        else
        {
            var total = ProfilePlanner.EstimateTotal(
                input.Profile,
                latency ?? NetworkTesterDefaults.LatencyDefaultDuration,
                perDirection ?? NetworkTesterDefaults.ThroughputDefaultDurationPerDirection);
            footer = $"Total about {DisplayText.Duration(total)} · Stop ends it within {DisplayText.Duration(NetworkTesterDefaults.StopWithin)} and keeps what was measured";
        }

        return new RunTestValidation(errors, canStart, footer, latency, rate, perDirection, loadBox);
    }

    /// <summary>The engine-side half: the same ranges and messages for a typed request (null = profile default).</summary>
    public static IReadOnlyList<ValidationMessage> Validate(RunRequest request, LinkSettings link)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(link);
        RequireUserProfile(request.Profile);

        var errors = new List<ValidationMessage>();
        if (UsesLatencyDuration(request.Profile) && request.LatencyDuration is { } latency && !IsLatencyDurationValid(latency))
        {
            errors.Add(new(LatencyField, LatencyRangeMessage));
        }

        if (UsesLoad(request.Profile))
        {
            if (request.RateMbps is { } rate && !IsRateValid(rate, link))
            {
                errors.Add(new(RateField, RateRangeMessage(link)));
            }

            if (request.DurationPerDirection is { } perDirection && !IsDurationPerDirectionValid(perDirection))
            {
                errors.Add(new(DurationPerDirectionField, DurationPerDirectionRangeMessage));
            }
        }

        return errors;
    }

    /// <summary>1 minute to 24 hours, inclusive.</summary>
    public static bool IsLatencyDurationValid(TimeSpan duration) =>
        duration >= NetworkTesterDefaults.LatencyMinDuration && duration <= NetworkTesterDefaults.LatencyMaxDuration;

    /// <summary>5 seconds to 1 hour, inclusive.</summary>
    public static bool IsDurationPerDirectionValid(TimeSpan duration) =>
        duration >= NetworkTesterDefaults.ThroughputMinDurationPerDirection
        && duration <= NetworkTesterDefaults.ThroughputMaxDurationPerDirection;

    /// <summary>1 Mbit/s to the effective link speed, inclusive.</summary>
    public static bool IsRateValid(int rateMbps, LinkSettings link) => IsRateMbps(rateMbps, link);

    /// <summary>"Enter 1 to 800 Mbit/s (the link speed set in Edit device)." or the blank-link wording.</summary>
    public static string RateRangeMessage(LinkSettings link)
    {
        ArgumentNullException.ThrowIfNull(link);
        var range = $"Enter {DisplayText.Count(NetworkTesterDefaults.ThroughputMinRateMbps)} to {DisplayText.Mbps(link.EffectiveLinkSpeedMbps)}";
        return link.LinkSpeedMbps is null
            ? range + " (no link speed set in Edit device)."
            : range + " (the link speed set in Edit device).";
    }

    /// <summary>Throughput and Commission link load the link (rate, duration each way, tick).</summary>
    internal static bool UsesLoad(ProfileKind profile) => profile is ProfileKind.Throughput or ProfileKind.CommissionLink;

    /// <summary>Latency and Commission link take a typed latency duration.</summary>
    internal static bool UsesLatencyDuration(ProfileKind profile) => profile is ProfileKind.Latency or ProfileKind.CommissionLink;

    private static bool IsRateMbps(double rateMbps, LinkSettings link)
    {
        ArgumentNullException.ThrowIfNull(link);
        return rateMbps >= NetworkTesterDefaults.ThroughputMinRateMbps && rateMbps <= link.EffectiveLinkSpeedMbps;
    }

    private static bool IsLatencySeconds(double seconds) =>
        seconds >= NetworkTesterDefaults.LatencyMinDuration.TotalSeconds
        && seconds <= NetworkTesterDefaults.LatencyMaxDuration.TotalSeconds;

    private static bool IsDurationPerDirectionSeconds(double seconds) =>
        seconds >= NetworkTesterDefaults.ThroughputMinDurationPerDirection.TotalSeconds
        && seconds <= NetworkTesterDefaults.ThroughputMaxDurationPerDirection.TotalSeconds;

    private static int SecondsIn(DurationUnit unit) => unit switch
    {
        DurationUnit.Seconds => 1,
        DurationUnit.Minutes => SecondsPerMinute,
        DurationUnit.Hours => SecondsPerHour,
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "Unknown duration unit."),
    };

    private static void RequireUserProfile(ProfileKind profile)
    {
        if (!ProfilePlanner.IsUserProfile(profile))
        {
            throw new ArgumentOutOfRangeException(nameof(profile), profile, "Run test validates the four user profiles only.");
        }
    }
}

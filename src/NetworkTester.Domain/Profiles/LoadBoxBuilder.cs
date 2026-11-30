using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Formatting;

namespace NetworkTester.Domain.Profiles;

/// <summary>Builds the load box texts word for word from the TestModal mockup.</summary>
public static class LoadBoxBuilder
{
    private const int Directions = 2;
    private const int BitsPerByte = 8;
    private const double BitsPerMegabit = 1e6;
    private const string AboveHalf = " · above half";

    public static LoadBox Build(int rateMbps, TimeSpan durationPerDirection, LinkSettings link, string localName, string peerName)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(rateMbps, NetworkTesterDefaults.ThroughputMinRateMbps);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(durationPerDirection, TimeSpan.Zero);
        ArgumentNullException.ThrowIfNull(link);
        ArgumentException.ThrowIfNullOrWhiteSpace(localName);
        ArgumentException.ThrowIfNullOrWhiteSpace(peerName);

        var linkMbps = link.EffectiveLinkSpeedMbps;
        var percent = PercentOfLink(rateMbps, linkMbps);
        var isRed = IsAboveHalf(rateMbps, linkMbps);
        var load = durationPerDirection * Directions;
        var each = DisplayText.Duration(durationPerDirection);
        var loadText = DisplayText.Duration(load);
        var volume = DisplayText.Volume(VolumeBytes(rateMbps, durationPerDirection));

        var warning = isRed
            ? $"Above half of the link. {DisplayText.Count(rateMbps)} of {DisplayText.Mbps(linkMbps)} leaves little room for real users: calls and applications on this link will likely slow down or drop for about {loadText}. Use a quiet time."
            : "Users on this link may notice it while it runs. Half of the link or less leaves room for them.";
        var tick = isRed
            ? $"I understand this uses {DisplayText.Percent(percent)} of the production link and will affect users for about {loadText}"
            : $"I understand this loads the production link for about {loadText}";

        return new LoadBox(
            rateMbps,
            percent,
            isRed,
            RateNote(rateMbps, link),
            $"{DisplayText.Mbps(rateMbps)} ({DisplayText.Percent(percent)})",
            $"{each} {DisplayText.Direction(localName, peerName)},",
            $"then {each} {DisplayText.Direction(peerName, localName)}",
            volume,
            warning,
            durationPerDirection > NetworkTesterDefaults.LongLoadThreshold
                ? $"Long load: {peerName} can refuse a duration above its own limit, and Stop ends it at any time."
                : null,
            link.Metered ? $"{peerName} is a metered link: {volume} counts against its data allowance." : null,
            tick,
            load);
    }

    /// <summary>
    /// The note beside the Rate field: "50 % of the 800 Mbit/s link speed" (" · above half" when red), or, for a
    /// missing or out-of-range rate, "link speed 800 Mbit/s". A blank link speed names the 100 Mbit/s cap.
    /// </summary>
    public static string RateNote(int? rateMbps, LinkSettings link)
    {
        ArgumentNullException.ThrowIfNull(link);
        var linkMbps = link.EffectiveLinkSpeedMbps;
        var linkText = DisplayText.Mbps(linkMbps);
        var blank = link.LinkSpeedMbps is null;

        if (rateMbps is not { } rate || !RunTestValidator.IsRateValid(rate, link))
        {
            return blank ? $"cap {linkText} (no link speed set)" : $"link speed {linkText}";
        }

        var percent = DisplayText.Percent(PercentOfLink(rate, linkMbps));
        var note = blank ? $"{percent} of the {linkText} cap (no link speed set)" : $"{percent} of the {linkText} link speed";
        return IsAboveHalf(rate, linkMbps) ? note + AboveHalf : note;
    }

    /// <summary>Planned bytes over both directions: rate x 2 x duration / 8 (M-13).</summary>
    public static long VolumeBytes(int rateMbps, TimeSpan durationPerDirection)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(rateMbps);
        ArgumentOutOfRangeException.ThrowIfLessThan(durationPerDirection, TimeSpan.Zero);
        return (long)Rounding.HalfUp(rateMbps * BitsPerMegabit * Directions * durationPerDirection.TotalSeconds / BitsPerByte);
    }

    private static int PercentOfLink(int rateMbps, int linkMbps) => (int)Rounding.HalfUp(rateMbps * 100.0 / linkMbps);

    /// <summary>Red exactly above half (PRP 02 G11): 401 of 800 is red although its percent reads "50 %".</summary>
    private static bool IsAboveHalf(int rateMbps, int linkMbps) =>
        (long)rateMbps * 100 > (long)linkMbps * NetworkTesterDefaults.LoadWarningPercent;
}

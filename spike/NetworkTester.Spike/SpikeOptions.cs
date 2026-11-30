using System.Globalization;

namespace NetworkTester.Spike;

/// <summary>
/// Command line: <c>NetworkTester.Spike &lt;proof&gt; [--label &lt;name&gt;] [--out &lt;dir&gt;] [--seconds &lt;n&gt;]
/// [--target &lt;folder&gt;]</c>. The label is a placeholder (<c>DevPC</c>,
/// <c>Branch-02-Win10</c>), never a real name (G16).
/// </summary>
internal sealed record SpikeOptions(string Proof, string Label, string OutputDirectory, int? Seconds, string? Target)
{
    private const int MinSeconds = 1;
    private const int MaxSeconds = 3600;

    public static SpikeOptions? Parse(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (args.Length == 0 || args[0].StartsWith('-'))
        {
            return null;
        }

        var label = "DevPC";
        var output = Path.Combine(AppContext.BaseDirectory, "spike-results");
        int? seconds = null;
        string? target = null;
        for (var i = 1; i < args.Length; i++)
        {
            var value = i + 1 < args.Length ? args[i + 1] : null;
            if (value is null)
            {
                return null;
            }

            switch (args[i])
            {
                case "--label":
                    label = value;
                    break;
                case "--out":
                    output = Path.GetFullPath(value);
                    break;
                case "--seconds":
                    if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) || parsed is < MinSeconds or > MaxSeconds)
                    {
                        return null;
                    }

                    seconds = parsed;
                    break;
                case "--target":
                    target = Path.GetFullPath(value);
                    break;
                default:
                    return null;
            }

            i++;
        }

        if (label.Length == 0 || label.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            return null;
        }

        return new SpikeOptions(args[0], label, output, seconds, target);
    }
}

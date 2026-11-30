namespace NetworkTester.Platform.Windows.Firewall;

/// <summary>
/// The netsh arguments of the ONE deletion (PRP 20 G6), built only from
/// <see cref="NetshFirewallRuleRemover.DeleteRuleArgumentsFormat"/>: the exe path is quoted once and nothing goes through
/// cmd.exe, so spaces, "&amp;" and "%" are plain characters. A path with a quote (impossible on Windows) is refused.
/// </summary>
internal static class NetshCommand
{
    private static readonly System.Text.CompositeFormat s_delete = System.Text.CompositeFormat.Parse(NetshFirewallRuleRemover.DeleteRuleArgumentsFormat);

    public static string DeleteRuleArguments(string exePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(exePath);
        if (exePath.Contains('"', StringComparison.Ordinal))
        {
            throw new ArgumentException("The program path contains a quote, so no rule is deleted.", nameof(exePath));
        }

        if (!Path.IsPathFullyQualified(exePath))
        {
            throw new ArgumentException("The program path is not a full path, so no rule is deleted.", nameof(exePath));
        }

        return string.Format(System.Globalization.CultureInfo.InvariantCulture, s_delete, exePath);
    }
}

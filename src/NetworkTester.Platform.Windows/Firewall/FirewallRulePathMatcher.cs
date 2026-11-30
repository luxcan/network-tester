namespace NetworkTester.Platform.Windows.Firewall;

/// <summary>
/// Whether a firewall rule's program is this exe (PRP 20 G5): environment variables expanded, the full path resolved,
/// the long form of an 8.3 short name taken, and compared without case. Only the WHOLE path matches: another exe, a
/// sibling copy in another folder or a longer name that starts with this one never does, nor does a rule with no program.
/// </summary>
internal static class FirewallRulePathMatcher
{
    public static bool Matches(string? ruleProgram, string exePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(exePath);
        if (string.IsNullOrWhiteSpace(ruleProgram) || Normalise(ruleProgram) is not { } rule)
        {
            return false;
        }

        return Normalise(exePath) is { } exe && string.Equals(rule, exe, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The comparable form of a path; null when it is not a valid local path at all.</summary>
    internal static string? Normalise(string path)
    {
        try
        {
            var full = Path.GetFullPath(Environment.ExpandEnvironmentVariables(path.Trim().Trim('"')));
            return File.Exists(full) ? LongPath.Of(full) : full;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException or IOException)
        {
            return null;
        }
    }
}

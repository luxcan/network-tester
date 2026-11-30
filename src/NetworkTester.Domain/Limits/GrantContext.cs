namespace NetworkTester.Domain.Limits;

/// <summary>
/// What <see cref="LimitPolicy.Grant"/> needs beyond the spec and limits: the two device names for the reason
/// sentences, whether the heavy lease is free, and how many heavy tests ran in the last hour (P-9.1, P-9.3).
/// </summary>
public sealed record GrantContext(string ResponderName, string RequesterName, bool HeavyLeaseFree, int HeavyTestsInLastHour)
{
    private readonly string _responderName = RequireName(ResponderName, nameof(ResponderName));
    private readonly string _requesterName = RequireName(RequesterName, nameof(RequesterName));
    private readonly int _heavyTestsInLastHour = RequireCount(HeavyTestsInLastHour, nameof(HeavyTestsInLastHour));

    public string ResponderName
    {
        get => _responderName;
        init => _responderName = RequireName(value, nameof(ResponderName));
    }

    public string RequesterName
    {
        get => _requesterName;
        init => _requesterName = RequireName(value, nameof(RequesterName));
    }

    public int HeavyTestsInLastHour
    {
        get => _heavyTestsInLastHour;
        init => _heavyTestsInLastHour = RequireCount(value, nameof(HeavyTestsInLastHour));
    }

    private static string RequireName(string value, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value, name);
        return value;
    }

    private static int RequireCount(int value, string name)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value, name);
        return value;
    }
}

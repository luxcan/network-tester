namespace NetworkTester.Storage.Stores;

/// <summary>Times are stored as UTC ticks (PRP 05 G7) and read back with a zero offset.</summary>
internal static class StoredTime
{
    public static DateTimeOffset FromTicks(long utcTicks) => new(utcTicks, TimeSpan.Zero);

    public static DateTimeOffset? FromTicks(long? utcTicks) => utcTicks is { } ticks ? FromTicks(ticks) : null;
}

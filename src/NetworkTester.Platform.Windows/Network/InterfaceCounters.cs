using NetworkTester.Platform.Windows.Interop;

namespace NetworkTester.Platform.Windows.Network;

/// <summary>
/// One interface's facts and counters from <c>GetIfEntry2</c> (PRP 13): octets include the link-layer headers (G6),
/// link speeds are nominal for virtual cards (G7).
/// </summary>
internal readonly record struct InterfaceCounters(
    uint Index,
    Guid InterfaceGuid,
    string Alias,
    string Description,
    uint Type,
    int TunnelType,
    int PhysicalMediumType,
    long SpeedBps,
    ulong InOctets,
    ulong OutOctets,
    ulong Errors,
    ulong Discards)
{
    /// <summary>The interface's current row; null when Windows has no such interface (it went away).</summary>
    public static unsafe InterfaceCounters? Read(uint index)
    {
        var row = new HostMetricsNativeMethods.MibIfRow2 { InterfaceIndex = index };
        if (HostMetricsNativeMethods.GetIfEntry2(ref row) != HostMetricsNativeMethods.NoError)
        {
            return null;
        }

        var speed = Math.Max(row.ReceiveLinkSpeed, row.TransmitLinkSpeed);
        return new InterfaceCounters(
            row.InterfaceIndex,
            row.InterfaceGuid,
            Text(row.Alias),
            Text(row.Description),
            row.Type,
            row.TunnelType,
            row.PhysicalMediumType,
            speed >= long.MaxValue ? 0 : (long)speed,
            row.InOctets,
            row.OutOctets,
            row.InErrors + row.OutErrors,
            row.InDiscards + row.OutDiscards);
    }

    private static unsafe string Text(ushort* chars)
    {
        var span = new ReadOnlySpan<char>(chars, HostMetricsNativeMethods.MibIfRow2.MaxStringChars);
        var end = span.IndexOf('\0');
        return new string(end < 0 ? span : span[..end]);
    }
}

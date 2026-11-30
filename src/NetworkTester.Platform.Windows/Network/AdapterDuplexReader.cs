using System.Globalization;
using System.Management;
using Microsoft.Extensions.Logging;
using NetworkTester.Domain;

namespace NetworkTester.Platform.Windows.Network;

/// <summary>
/// The card's duplex from CIM <c>MSFT_NetAdapter.FullDuplex</c> in <c>root\StandardCimv2</c>, matched by interface
/// index (no admin). WMI can take 100–500 ms and sometimes hangs (PRP 13 G12), so it is read once per run, on a pool
/// thread, with a 2 s cap; null when it times out, fails or the card does not say (a virtual card).
/// </summary>
internal sealed partial class AdapterDuplexReader(ILogger<AdapterDuplexReader> logger)
{
    private const string Scope = @"root\StandardCimv2";

    public bool? FullDuplex(uint interfaceIndex)
    {
        var query = Task.Run(() => Query(interfaceIndex));
        try
        {
            if (query.Wait(NetworkTesterDefaults.NicDuplexTimeout))
            {
                return query.Result;
            }
        }
        catch (AggregateException ex) when (ex.InnerException is { } inner
            && (inner is ManagementException || inner is UnauthorizedAccessException || inner is System.Runtime.InteropServices.COMException))
        {
            var error = inner.GetType().Name;
            LogFailed(logger, interfaceIndex, error);
            return null;
        }

        LogTimedOut(logger, interfaceIndex);
        _ = query.ContinueWith(
            t =>
            {
                var error = t.Exception!.InnerException!.GetType().Name;
                LogFailed(logger, interfaceIndex, error);
            },
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default);
        return null;
    }

    private static bool? Query(uint interfaceIndex)
    {
        var text = string.Create(CultureInfo.InvariantCulture, $"SELECT FullDuplex FROM MSFT_NetAdapter WHERE InterfaceIndex = {interfaceIndex}");
        using var searcher = new ManagementObjectSearcher(Scope, text);
        using var results = searcher.Get();
        foreach (var item in results)
        {
            using (item)
            {
                return item["FullDuplex"] is bool full ? full : null;
            }
        }

        return null;
    }

    [LoggerMessage(EventId = 13010, Level = LogLevel.Information, Message = "The duplex of interface {Index} could not be read: {Error}")]
    private static partial void LogFailed(ILogger logger, uint index, string error);

    [LoggerMessage(EventId = 13011, Level = LogLevel.Information, Message = "The duplex of interface {Index} took longer than 2 s; left unknown")]
    private static partial void LogTimedOut(ILogger logger, uint index);
}

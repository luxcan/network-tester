using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Microsoft.Extensions.Logging;
using NetworkTester.Engine.Platform;
using NetworkTester.Platform.Windows.Power;

namespace NetworkTester.Platform.Windows.Network;

/// <summary>Host name, user, OS build, IPv4 addresses and Windows' excluded port ranges (read-only).</summary>
public sealed partial class LocalSystemInfo(TimeProvider time, ILogger<LocalSystemInfo> logger) : ILocalSystemInfo
{
    private static readonly TimeSpan s_cacheFor = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan s_netshTimeout = TimeSpan.FromSeconds(5);

    private readonly Lock _gate = new();
    private IReadOnlyList<PortRange>? _excluded;
    private DateTimeOffset _excludedReadUtc;

    public string Hostname => Dns.GetHostName();

    public string UserName => Environment.UserName;

    public string OsBuild => Environment.OSVersion.Version.ToString();

    /// <summary>The active power plan (PRP 13, read each time: the user may switch it).</summary>
    public string PowerPlanName => PowerPlanReader.ActivePlanName();

    public IReadOnlyList<LocalAddress> LocalIPv4Addresses() =>
        [.. NetworkInterface.GetAllNetworkInterfaces()
            .Where(nic => nic.OperationalStatus == OperationalStatus.Up && nic.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(nic => nic.GetIPProperties().UnicastAddresses
                .Where(address => address.Address.AddressFamily == AddressFamily.InterNetwork)
                .Select(address => new LocalAddress(nic.Name, address.Address)))];

    public IReadOnlyList<PortRange> ExcludedPortRanges()
    {
        lock (_gate)
        {
            var now = time.GetUtcNow();
            if (_excluded is null || now - _excludedReadUtc >= s_cacheFor)
            {
                _excluded = [.. ReadExcluded(isUdp: false), .. ReadExcluded(isUdp: true)];
                _excludedReadUtc = now;
            }

            return _excluded;
        }
    }

    /// <summary>
    /// Keeps the lines whose first two tokens are integers (start, end), optionally followed by "*" (an administered
    /// exclusion); every label and rule line is ignored, so the parse does not depend on the Windows language.
    /// </summary>
    internal static IReadOnlyList<PortRange> ParseExcludedRanges(string netshOutput, bool isUdp)
    {
        ArgumentNullException.ThrowIfNull(netshOutput);
        var ranges = new List<PortRange>();
        foreach (var line in netshOutput.Split('\n'))
        {
            var tokens = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length >= 2
                && int.TryParse(tokens[0], NumberStyles.None, CultureInfo.InvariantCulture, out var start)
                && int.TryParse(tokens[1], NumberStyles.None, CultureInfo.InvariantCulture, out var end)
                && tokens.Skip(2).All(token => token == "*")
                && start <= end)
            {
                ranges.Add(new PortRange(start, end, isUdp));
            }
        }

        return ranges;
    }

    private IReadOnlyList<PortRange> ReadExcluded(bool isUdp)
    {
        var protocol = isUdp ? "udp" : "tcp";
        var start = new ProcessStartInfo("netsh", $"interface ipv4 show excludedportrange protocol={protocol}")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
        };
        try
        {
            using var process = Process.Start(start)
                ?? throw new InvalidOperationException("netsh did not start.");
            var output = process.StandardOutput.ReadToEndAsync();
            if (!process.WaitForExit(s_netshTimeout) || !output.Wait(s_netshTimeout))
            {
                process.Kill();
                throw new TimeoutException("netsh did not answer in time.");
            }

            return process.ExitCode == 0
                ? ParseExcludedRanges(output.Result, isUdp)
                : throw new InvalidOperationException($"netsh exited with code {process.ExitCode}.");
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or TimeoutException)
        {
            LogExcludedRangesUnavailable(logger, protocol, ex);
            return [];
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Excluded {Protocol} port ranges could not be read")]
    private static partial void LogExcludedRangesUnavailable(ILogger logger, string protocol, Exception exception);
}

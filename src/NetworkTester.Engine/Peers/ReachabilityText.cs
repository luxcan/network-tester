using System.Globalization;
using NetworkTester.Domain.Formatting;
using NetworkTester.Protocol.Messages;

namespace NetworkTester.Engine.Peers;

/// <summary>The ONE wording of Settings › Firewall's "Reachable" row and of the "Check reachability" result (PRP 20 § 5).</summary>
internal static class ReachabilityText
{
    public const string NotYet = "Not yet: no paired device has reached this one since Network Tester started";

    public const string NoDialablePeer = "No paired device that can reach this one is online. Check reachability needs one.";

    public static string Yes(string peerName, int controlPort, int dataPort, DateTimeOffset atUtc, TimeZoneInfo zone) =>
        "Yes · " + peerName + " reached ports " + DisplayText.PortPair(controlPort, dataPort) + " at " + DisplayText.TimeOfDay(atUtc, zone);

    public static string Partly(string peerName, int controlPort, int dataPort, DateTimeOffset atUtc, TimeZoneInfo zone) =>
        "Partly · " + peerName + " reached port " + Port(controlPort) + " at " + DisplayText.TimeOfDay(atUtc, zone)
        + "; the data port " + Port(dataPort) + " has not been reached yet";

    public static string AllOk(string peerName, int controlPort, int dataPort) =>
        peerName + " reached ports " + DisplayText.PortPair(controlPort, dataPort) + " just now.";

    public static string DataBlocked(string peerName, int controlPort, int dataPort, bool tcpReached, bool udpReached)
    {
        var blocked = (tcpReached, udpReached) switch
        {
            (true, false) => "UDP",
            (false, true) => "TCP",
            _ => "TCP and UDP",
        };
        return peerName + " reached port " + Port(controlPort) + " but not " + Port(dataPort) + " (" + blocked + "): ask IT to open the data port.";
    }

    public static string ControlBlocked(string peerName, int controlPort) =>
        peerName + " could not reach port " + Port(controlPort) + ": ask IT to open it, or check the line under Managed by.";

    public static string NoAnswer(string peerName) => peerName + " did not answer the check. Try again in a minute.";

    public static bool IsReached(ReachabilityResult result) => result == ReachabilityResult.Ok;

    private static string Port(int port) => port.ToString(CultureInfo.InvariantCulture);
}

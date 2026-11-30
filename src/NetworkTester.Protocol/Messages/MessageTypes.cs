namespace NetworkTester.Protocol.Messages;

/// <summary>Every envelope <c>type</c> string (protocol.md P-4).</summary>
public static class MessageTypes
{
    public const string Hello = "Hello";
    public const string HelloAck = "HelloAck";
    public const string PairStart = "PairStart";
    public const string PairChallenge = "PairChallenge";
    public const string PairConfirm = "PairConfirm";
    public const string PairIdentity = "PairIdentity";
    public const string PairResult = "PairResult";
    public const string TestRequest = "TestRequest";
    public const string TestAccept = "TestAccept";
    public const string TestReject = "TestReject";
    public const string Start = "Start";
    public const string Progress = "Progress";
    public const string Stop = "Stop";
    public const string Result = "Result";
    public const string ResultAck = "ResultAck";
    public const string Ping = "Ping";
    public const string Bye = "Bye";
    public const string AddressAnnounce = "AddressAnnounce";
    public const string PeerStatus = "PeerStatus";
    public const string ReachabilityRequest = "ReachabilityRequest";
    public const string ReachabilityReport = "ReachabilityReport";
    public const string MonitoringMinute = "MonitoringMinute";
    public const string Error = "Error";

    /// <summary>Every type of P-4, in catalogue order.</summary>
    public static IReadOnlyList<string> All { get; } =
    [
        Hello, HelloAck, PairStart, PairChallenge, PairConfirm, PairIdentity, PairResult, TestRequest, TestAccept,
        TestReject, Start, Progress, Stop, Result, ResultAck, Ping, Bye, AddressAnnounce, PeerStatus,
        ReachabilityRequest, ReachabilityReport, MonitoringMinute, Error,
    ];

    private static readonly HashSet<string> s_known = new(All, StringComparer.Ordinal);

    /// <summary>False → the receiver answers <c>Error{UnsupportedType, detail: type}</c> and keeps the connection (P-3).</summary>
    public static bool IsKnown(string? type) => type is not null && s_known.Contains(type);
}

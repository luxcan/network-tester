namespace NetworkTester.Protocol.Messages;

/// <summary>One port's answer in <c>ReachabilityReport</c> (protocol.md P-4.1); UDP uses <see cref="Ok"/> / <see cref="NoAnswer"/>.</summary>
public enum ReachabilityResult
{
    Ok,
    Refused,
    TimedOut,
    NoAnswer,
}

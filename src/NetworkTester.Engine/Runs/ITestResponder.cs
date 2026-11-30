using NetworkTester.Domain.Specs;

namespace NetworkTester.Engine.Runs;

/// <summary>
/// The responder half of one test kind, keyed in DI by <see cref="TestKind"/>. Serves an armed session from
/// <c>Start</c> until it is done or its token is cancelled (Stop, dead-man, connection closed), and
/// returns its report (the partial one on cancellation, when it has one).
/// </summary>
public interface ITestResponder
{
    TestKind Kind { get; }

    Task<ResponderReport> ServeAsync(TestSpec granted, IResponderSession session, CancellationToken ct);
}

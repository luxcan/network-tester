using NetworkTester.Domain.Specs;

namespace NetworkTester.Engine.Runs;

/// <summary>
/// The initiator half of one test kind (FEATURES 2.8 Test plug-in shape), keyed in DI by <see cref="TestKind"/>:
/// <c>services.AddKeyedSingleton&lt;ITestRunner, UdpEchoRunner&gt;(TestKind.UdpEcho)</c>. Returns raw data; the
/// coordinator calls the analysers (through <see cref="TestRunnerOutput.ApplyTo"/>) and awaits the peer's Result.
/// On cancellation it returns within 50 ms, with the partial output when it has one.
/// </summary>
public interface ITestRunner
{
    TestKind Kind { get; }

    Task<TestRunnerOutput> RunAsync(TestSpec granted, ITestSession session, IProgress<RunSample> progress, CancellationToken ct);
}

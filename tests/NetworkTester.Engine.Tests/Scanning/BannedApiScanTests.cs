using System.Text.RegularExpressions;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Scanning;

/// <summary>
/// The measurement path (namespaces <c>NetworkTester.Engine.Timing</c> and <c>NetworkTester.Engine.Runners.*</c>)
/// never sleeps, never uses a coarse timer and never allocates per packet (CLAUDE.md § Measurement, PRP 22). Since PRP 09
/// both namespaces exist, so every scan also asserts it visited files (G10), and Engine reads time only through
/// <c>IMonotonicClock</c>: no <c>Stopwatch.</c> outside <c>Timing/TimeProviderMonotonicClock.cs</c> (PRP 22 G1).
/// </summary>
public sealed partial class BannedApiScanTests
{
    private const string Engine = "NetworkTester.Engine";
    private const string ClockFile = "Timing/TimeProviderMonotonicClock.cs";
    private static readonly string[] s_measurementNamespaces = ["NetworkTester.Engine.Timing", "NetworkTester.Engine.Runners"];

    [Fact]
    public void Code_MeasurementPath_HasNoBannedTimingOrAllocatingCalls()
    {
        var files = MeasurementPathFiles();
        files.Should().NotBeEmpty("Engine.Timing and Engine.Runners exist since PRP 09 (G10)");

        var offenders = SourceScanner.Find(files, BannedTimingCall())
            .Concat(AllocatingSendTo(files))
            .Select(match => match.ToString())
            .ToList();

        offenders.Should().BeEmpty("pacing is a waitable timer + spin and sends use SendTo(span, flags, SocketAddress) (PRP 09)");
    }

    [Fact]
    public void Code_MeasurementPath_HasNoLoggerCallOnHotPath()
    {
        SourceScanner.Files(Engine).Should().NotBeEmpty();
        MeasurementPathFiles().Should().NotBeEmpty();
        SourceScanner.FindInMethods(SourceScanner.Files(Engine), HotLoopName(), AnyCode())
            .Should().NotBeEmpty("the scan sees the send and receive loops it guards (G10)");

        var offenders = SourceScanner.FindInMethods(SourceScanner.Files(Engine), HotLoopName(), LoggerCall())
            .Select(match => match.ToString())
            .ToList();

        offenders.Should().BeEmpty("logging belongs to the once-per-second summaries, never a per-packet loop");
    }

    [Fact]
    public void Code_EngineNeverReadsStopwatchDirectly()
    {
        var files = SourceScanner.Files(Engine)
            .Where(file => !file.EndsWith(ClockFile, StringComparison.OrdinalIgnoreCase))
            .ToList();
        files.Should().NotBeEmpty();
        SourceScanner.Files(Engine).Should().Contain(file => file.EndsWith(ClockFile, StringComparison.OrdinalIgnoreCase));

        var offenders = SourceScanner.Find(files, StopwatchRead()).Select(match => match.ToString()).ToList();

        offenders.Should().BeEmpty("intervals come from IMonotonicClock: FakeTimeProvider runs at 10 MHz, not Stopwatch.Frequency (PRP 22 G1)");
    }

    [Fact]
    public void StopwatchRead_Sample_IsFound()
    {
        const string sample = "class P\r\n{\r\n    long M() => System.Diagnostics.Stopwatch.GetTimestamp();\r\n    long F => Stopwatch .Frequency;\r\n}\r\n";

        SourceScanner.FindInText("P.cs", sample, StopwatchRead()).Should().HaveCount(2);
    }

    [Fact]
    public void BannedTimingCall_SampleWithThreadSleep_IsFound()
    {
        const string sample = "namespace NetworkTester.Engine.Timing;\r\nclass P\r\n{\r\n    void M() { Thread.Sleep(1); }\r\n}\r\n";

        SourceScanner.FindInText("Probe.cs", sample, BannedTimingCall()).Should().ContainSingle().Which.Line.Should().Be(4);
    }

    [Theory]
    [InlineData("socket.SendTo(buffer, remoteEndPoint);", true)]
    [InlineData("socket.SendTo(buffer, SocketFlags.None, new IPEndPoint(IPAddress.Loopback, 9));", true)]
    [InlineData("socket.SendTo(span, SocketFlags.None, _peerAddress);", false)]
    public void AllocatingSendTo_Sample_ClassifiedByArgumentShape(string call, bool flagged)
    {
        var sample = "class P\r\n{\r\n    void M() { " + call + " }\r\n}\r\n";

        var calls = SourceScanner.CallsInText("Probe.cs", sample, "SendTo");

        calls.Should().ContainSingle();
        IsAllocatingSendTo(calls[0].Arguments).Should().Be(flagged);
    }

    [Fact]
    public void LoggerCall_InsideSendLoopSample_IsFound()
    {
        const string sample = "class P\r\n{\r\n    void SendLoop()\r\n    {\r\n        LogProbeSent(_logger, 1);\r\n    }\r\n\r\n"
            + "    void Summary() { LogSummary(_logger); }\r\n}\r\n";

        var found = SourceScanner.FindInMethodsInText("P.cs", sample, HotLoopName(), LoggerCall());

        found.Should().ContainSingle().Which.Line.Should().Be(5);
    }

    private static List<string> MeasurementPathFiles() =>
        [.. s_measurementNamespaces.SelectMany(prefix => SourceScanner.Files(Engine, prefix)).Distinct(StringComparer.Ordinal)];

    private static IEnumerable<SourceMatch> AllocatingSendTo(IEnumerable<string> files) =>
        SourceScanner.Calls(files, "SendTo").Where(call => IsAllocatingSendTo(call.Arguments)).Select(call => call.Match);

    /// <summary>Only <c>SendTo(ReadOnlySpan&lt;byte&gt;, SocketFlags, SocketAddress)</c> is allocation-free; its third argument names an address.</summary>
    private static bool IsAllocatingSendTo(IReadOnlyList<string> arguments) =>
        arguments.Count != 3
        || !arguments[2].Contains("address", StringComparison.OrdinalIgnoreCase)
        || arguments[2].Contains("EndPoint", StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex(@"\bTask\s*\.\s*Delay\b|\bThread\s*\.\s*Sleep\b|\bSystem\s*\.\s*Threading\s*\.\s*Timer\b|\bnew\s+Timer\s*\(|\bSystem\s*\.\s*Timers\b|\btimeBeginPeriod\b|\bPeriodicTimer\b|\bReceiveFrom\s*\([^;]*\bref\b", RegexOptions.CultureInvariant)]
    private static partial Regex BannedTimingCall();

    [GeneratedRegex(@"\S", RegexOptions.CultureInvariant)]
    private static partial Regex AnyCode();

    [GeneratedRegex(@"\bStopwatch\s*\.", RegexOptions.CultureInvariant)]
    private static partial Regex StopwatchRead();

    [GeneratedRegex(@"\w*(?:SendLoop|ReceiveLoop|EchoLoop)", RegexOptions.CultureInvariant)]
    private static partial Regex HotLoopName();

    [GeneratedRegex(@"\b_?logger\s*\.\s*Log|\bLog[A-Z]\w*\s*\(", RegexOptions.CultureInvariant)]
    private static partial Regex LoggerCall();
}

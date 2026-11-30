using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Platform;
using NetworkTester.Engine.Runs;
using NetworkTester.Engine.Tests.Support.Fakes;

namespace NetworkTester.Engine.Tests.Support.Loopback;

/// <summary>
/// How a <see cref="LoopbackPair"/> is built. By default both engines run on real time with an instant fake runner
/// and responder for every test kind; a test passes its own fakes (registered on BOTH engines, keyed by kind) or a
/// <c>FakeTimeProvider</c> shared by both. The UDP impairment proxy slot (PRP 22 <c>options.Udp</c>) is added by PRP 09
/// together with the data ports it sits in front of.
/// </summary>
internal sealed record LoopbackOptions
{
    public TimeProvider Time { get; init; } = TimeProvider.System;

    public IReadOnlyList<ITestRunner> Runners { get; init; } = [.. Enum.GetValues<TestKind>().Select(k => new FakeTestRunner(k))];

    public IReadOnlyList<ITestResponder> Responders { get; init; } = [.. Enum.GetValues<TestKind>().Select(k => new FakeTestResponder(k))];

    public string InitiatorName { get; init; } = "HQ";

    public string ResponderName { get; init; } = "Branch-02";

    /// <summary>How each side may dial the other, as recorded at pairing.</summary>
    public DialDirections InitiatorDials { get; init; } = DialDirections.Both;

    public DialDirections ResponderDials { get; init; } = DialDirections.Both;

    /// <summary>Extra Settings rows, by side, before the engines start.</summary>
    public IReadOnlyDictionary<string, string> InitiatorSettings { get; init; } = new Dictionary<string, string>();

    public IReadOnlyDictionary<string, string> ResponderSettings { get; init; } = new Dictionary<string, string>();

    /// <summary>False: the pair is built and paired, and the test starts the engines itself.</summary>
    public bool StartEngines { get; init; } = true;

    /// <summary>PRP 13: the pause before a due self-test starts by itself; never by default (a test runs one explicitly).</summary>
    public TimeSpan SelfTestSettleDelay { get; init; } = Timeout.InfiniteTimeSpan;

    /// <summary>PRP 14: continuous monitoring starts by itself; off by default so other tests see no monitoring frames.</summary>
    public bool Monitoring { get; init; }

    /// <summary>PRP 14: the first segment starts this long after the monitor (null = the next minute boundary).</summary>
    public TimeSpan? MonitoringFirstStartDelay { get; init; } = TimeSpan.FromMilliseconds(1_500);

    /// <summary>PRP 14: every segment's length (null = to the next whole hour).</summary>
    public TimeSpan? MonitoringSegmentLength { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>PRP 14: a scripted power-event source instead of Windows' (registered on BOTH engines).</summary>
    public IPowerEventsSource? Power { get; init; }

    /// <summary>PRP 14: the uptime monitoring reads at start (the reboot gap); null = Windows' tick count.</summary>
    public Func<TimeSpan>? Uptime { get; init; }
}

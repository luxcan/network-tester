using NetworkTester.Domain.Runs;
using NetworkTester.Protocol.Framing;
using NetworkTester.Protocol.Serialization;

namespace NetworkTester.Protocol.Tests.Support;

/// <summary>One golden message: its value and how to wrap and unwrap it with the body's own type.</summary>
internal sealed record GoldenFrame(string Name, string Type, object Body, RunId? RunId, long Seq, Func<Envelope> Wrap, Func<Envelope, object> Unwrap)
{
    public string BinPath => $"GoldenFrames/{Name}.bin";

    public string JsonPath => $"GoldenFrames/{Name}.json";

    public static GoldenFrame Of<T>(string name, string type, T body, RunId? runId, long seq)
        where T : notnull =>
        new(name, type, body, runId, seq, () => MessageSerializer.Wrap(type, body, runId, seq), envelope => MessageSerializer.Unwrap<T>(envelope));
}

using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Limits;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Monitoring;
using NetworkTester.Protocol.Framing;
using NetworkTester.Protocol.Messages;
using NetworkTester.Protocol.Probes;
using NetworkTester.Protocol.Serialization;

namespace NetworkTester.Engine.Tests.Support.Monitoring;

/// <summary>
/// A scripted peer link for <see cref="PairMonitor"/> tests: grants every segment as asked (or with <see cref="Grant"/>),
/// or refuses with <see cref="Refuse"/>; records every request and frame; lets the test push the responder's frames.
/// </summary>
internal sealed class FakeMonitoringLink : IMonitoringLink
{
    private readonly ConcurrentDictionary<RunId, Action<Envelope>> _subscribers = new();
    private long _seq;

    public ConcurrentQueue<(RunId Segment, TestRequestBody Request)> Requests { get; } = new();

    public ConcurrentQueue<(string Type, object? Body, RunId? Segment)> Sent { get; } = new();

    /// <summary>The granted spec for a requested one (null = as requested).</summary>
    public Func<UdpEchoSpec, UdpEchoSpec>? Grant { get; set; }

    /// <summary>When set, every request is refused with this reason and detail.</summary>
    public (TestRejectReason Reason, string Detail)? Refuse { get; set; }

    public IPAddress? RemoteAddressOf(DeviceId peer) => IPAddress.Loopback;

    public Task<Envelope?> RequestSegmentAsync(DeviceId peer, RunId segment, TestRequestBody request, CancellationToken ct)
    {
        Requests.Enqueue((segment, request));
        var seq = Interlocked.Increment(ref _seq);
        if (Refuse is { } refuse)
        {
            return Task.FromResult<Envelope?>(MessageSerializer.Wrap(MessageTypes.TestReject, new TestRejectBody(refuse.Reason, refuse.Detail), segment, seq));
        }

        var spec = (UdpEchoSpec)request.Spec;
        var granted = Grant?.Invoke(spec) ?? spec;
        var accept = new TestAcceptBody(
            SessionToken.NewRandom().ToArray(), RandomNumberGenerator.GetBytes(ProbeMac.KeyLength), granted, [], 60_000, Heavy: false, DataPort: 47_201);
        return Task.FromResult<Envelope?>(MessageSerializer.Wrap(MessageTypes.TestAccept, accept, segment, seq));
    }

    public ValueTask<bool> SendAsync<T>(DeviceId peer, string type, T body, RunId? segment, CancellationToken ct)
    {
        Sent.Enqueue((type, body, segment));
        return ValueTask.FromResult(true);
    }

    public IDisposable Subscribe(RunId segment, Action<Envelope> onFrame)
    {
        _subscribers[segment] = onFrame;
        return new Unsubscribe(this, segment);
    }

    /// <summary>The responder sends <paramref name="body"/> for <paramref name="segment"/>; false when nobody listens.</summary>
    public bool Push<T>(RunId segment, string type, T body)
    {
        if (!_subscribers.TryGetValue(segment, out var onFrame))
        {
            return false;
        }

        onFrame(MessageSerializer.Wrap(type, body, segment, Interlocked.Increment(ref _seq)));
        return true;
    }

    private sealed class Unsubscribe(FakeMonitoringLink owner, RunId segment) : IDisposable
    {
        public void Dispose() => owner._subscribers.TryRemove(segment, out _);
    }
}

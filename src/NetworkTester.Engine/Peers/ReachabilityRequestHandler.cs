using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetworkTester.Domain;
using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Profiles;
using NetworkTester.Domain.Runs;
using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Specs;
using NetworkTester.Engine.Control;
using NetworkTester.Engine.Hosting;
using NetworkTester.Engine.Persistence;
using NetworkTester.Engine.Runners.TcpConnect;
using NetworkTester.Engine.Runners.UdpEcho;
using NetworkTester.Engine.Runs;
using NetworkTester.Engine.Timing;
using NetworkTester.Protocol.Framing;
using NetworkTester.Protocol.Messages;
using NetworkTester.Protocol.Probes;
using NetworkTester.Protocol.Serialization;

namespace NetworkTester.Engine.Peers;

/// <summary>
/// The ASKED side of "Check reachability" (PRP 20 task 4): a paired peer's <c>ReachabilityRequest</c> on its link makes
/// this device dial back ONE <c>reachability</c> connection to that peer's control port (at the address its link comes
/// from, never one the request names), then, on that connection, one <c>TestRequest{tcpConnect, 1 attempt}</c> and one
/// <c>TestRequest{udpEcho, 3 probes at 5 pps}</c> run with the keyed runners, and the <c>ReachabilityReport</c> goes back
/// on the link. The check runs off the link's read loop; one at a time per peer. A dial that fails on TLS or identity
/// (the port answered, but no check can run) sends no report: the asker reads that as "did not answer".
/// </summary>
internal sealed partial class ReachabilityRequestHandler(
    IControlDialer dialer,
    IDeviceStore devices,
    IServiceProvider services,
    IOptionsMonitor<EngineOptions> options,
    IMonotonicClock clock,
    TimeProvider time,
    ILogger<ReachabilityRequestHandler> logger) : IPeerLinkMessageHandler
{
    private const string RequestedBy = "reachability check";

    private readonly ConcurrentDictionary<DeviceId, byte> _running = new();

    public IReadOnlyCollection<string> Types { get; } = [MessageTypes.ReachabilityRequest];

    /// <summary>The connect check: one attempt, the shortest interval, a 3 s timeout.</summary>
    internal static TcpConnectSpec ConnectSpec { get; } = new(1, NetworkTesterDefaults.MinConnectInterval, NetworkTesterDefaults.ReachabilityConnectTimeout);

    /// <summary>The UDP check: three small probes at 5 pps, an echo later than 1 s counts as none.</summary>
    internal static UdpEchoSpec EchoSpec { get; } = new(
        NetworkTesterDefaults.ReachabilityEchoRatePps,
        NetworkTesterDefaults.EchoMinPayloadBytes,
        NetworkTesterDefaults.EchoMinPayloadBytes,
        LargeEvery: 0,
        NetworkTesterDefaults.ReachabilityEchoDuration,
        WarmupProbes: 0,
        NetworkTesterDefaults.ReachabilityEchoLateThreshold,
        ProbeSchedule.Fixed,
        NetworkTesterDefaults.EchoDscp,
        MeasureUnderLoad: false);

    public Task HandleAsync(DeviceId peer, ControlConnection link, Envelope message, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(link);
        ArgumentNullException.ThrowIfNull(message);
        ReachabilityRequestBody body;
        try
        {
            body = MessageSerializer.Unwrap<ReachabilityRequestBody>(message);
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException)
        {
            LogBadRequest(logger, peer, ex);
            return Task.CompletedTask;
        }

        if (_running.TryAdd(peer, 0))
        {
            _ = Task.Run(() => AnswerAsync(peer, link, body), CancellationToken.None);
        }

        return Task.CompletedTask;
    }

    /// <summary>The dial-back and both data checks; null when the control port answered but no check could run.</summary>
    internal async Task<ReachabilityReportBody?> CheckAsync(DeviceId peerId, IPAddress address, ReachabilityRequestBody body, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(address);
        ArgumentNullException.ThrowIfNull(body);
        var peerName = (await devices.FindPeerAsync(peerId, ct).ConfigureAwait(false))?.Name ?? peerId.ToString();
        var localName = (await devices.GetLocalAsync(ct).ConfigureAwait(false))?.Name ?? peerId.ToString();
        var request = new DialRequest(address.ToString(), body.ControlPort, ControlPurposes.Reachability, peerId, peerName, options.CurrentValue.InterfaceAddress);
        var dial = await dialer.DialAsync(request, ct).ConfigureAwait(false);
        if (!dial.Succeeded)
        {
            return dial.Failure switch
            {
                DialFailure.Refused => Report(ReachabilityResult.Refused, ReachabilityResult.Refused, ReachabilityResult.NoAnswer),
                DialFailure.TimedOut or DialFailure.NoRoute or DialFailure.DnsFailed =>
                    Report(ReachabilityResult.TimedOut, ReachabilityResult.TimedOut, ReachabilityResult.NoAnswer),
                _ => null,
            };
        }

        var connection = dial.Connection!;
        await using (connection.ConfigureAwait(false))
        {
            var runId = RunId.New();
            var check = new Check(connection, runId, address, body.DataPort, localName, peerName);
            var tcp = await RunAsync(check, PhaseKind.ConnectTime, ConnectSpec, ct).ConfigureAwait(false) switch
            {
                TcpConnectRunnerOutput { Attempts: [{ Outcome: ConnectOutcome.Connected }, ..] } => ReachabilityResult.Ok,
                TcpConnectRunnerOutput { Attempts: [{ Outcome: ConnectOutcome.Refused }, ..] } => ReachabilityResult.Refused,
                _ => ReachabilityResult.TimedOut,
            };
            var udp = await RunAsync(check, PhaseKind.Latency, EchoSpec, ct).ConfigureAwait(false) is UdpEchoRunnerOutput echo
                && echo.Samples.Any(sample => sample.Status == EchoStatus.Received)
                ? ReachabilityResult.Ok
                : ReachabilityResult.NoAnswer;
            try
            {
                await connection.SendAsync(MessageTypes.Bye, new ByeBody(ByeReason.Done), null, ct).ConfigureAwait(false);
            }
            catch (IOException)
            {
                // The asker closed first; the report still goes on the link.
            }

            return Report(ReachabilityResult.Ok, tcp, udp);
        }
    }

    private ReachabilityReportBody Report(ReachabilityResult control, ReachabilityResult tcp, ReachabilityResult udp) =>
        new(control, tcp, udp, time.GetUtcNow());

    private async Task AnswerAsync(DeviceId peer, ControlConnection link, ReachabilityRequestBody body)
    {
        try
        {
            using var cap = new CancellationTokenSource(NetworkTesterDefaults.ReachabilityAnswerWithin, time);
            var report = await CheckAsync(peer, link.RemoteEndPoint.Address, body, cap.Token).ConfigureAwait(false);
            if (report is null)
            {
                LogNoReport(logger, peer);
                return;
            }

            await link.SendAsync(MessageTypes.ReachabilityReport, report, null, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or OperationCanceledException or InvalidOperationException)
        {
            LogCheckFailed(logger, peer, ex);
        }
        finally
        {
            _running.TryRemove(peer, out _);
        }
    }

    /// <summary>TestRequest → TestAccept → Start → the keyed runner; null when refused, unanswered or the runner failed.</summary>
    private async Task<TestRunnerOutput?> RunAsync(Check check, PhaseKind phase, TestSpec spec, CancellationToken ct)
    {
        var body = new TestRequestBody(phase, spec, ProfileKind.QuickCheck, new RequestedByDto(RequestedBy, check.LocalName), Preflight: false, time.GetUtcNow());
        await check.Connection.SendAsync(MessageTypes.TestRequest, body, check.RunId, ct).ConfigureAwait(false);
        if (await ReplyAsync(check, ct).ConfigureAwait(false) is not { Type: MessageTypes.TestAccept } reply)
        {
            return null;
        }

        var accept = MessageSerializer.Unwrap<TestAcceptBody>(reply);
        await check.Connection.SendAsync(MessageTypes.Start, new StartBody(), check.RunId, ct).ConfigureAwait(false);
        var session = new ReachabilityCheckSession(
            check.RunId, SessionToken.FromBytes(accept.SessionToken), accept.MacKey, check.Address, accept.DataPort ?? check.DataPort,
            check.LocalName, check.PeerName, clock);
        try
        {
            return await services.GetRequiredKeyedService<ITestRunner>(spec.Kind).RunAsync(accept.Granted, session, new IgnoredProgress(), ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogRunnerFailed(logger, spec.Kind, ex);
            return null;
        }
    }

    /// <summary>The grant of the request just sent; Progress and Result frames of the previous check are skipped.</summary>
    private static async Task<Envelope?> ReplyAsync(Check check, CancellationToken ct)
    {
        while (await check.Connection.ReceiveAsync(ct).ConfigureAwait(false) is { } envelope)
        {
            if (envelope.Type is MessageTypes.TestAccept or MessageTypes.TestReject && envelope.RunId == check.RunId)
            {
                return envelope;
            }

            if (envelope.Type is MessageTypes.Error or MessageTypes.Bye)
            {
                return null;
            }
        }

        return null;
    }

    [LoggerMessage(EventId = 20012, Level = LogLevel.Warning, Message = "A ReachabilityRequest from {Peer} could not be read")]
    private static partial void LogBadRequest(ILogger logger, DeviceId peer, Exception exception);

    [LoggerMessage(EventId = 20013, Level = LogLevel.Information, Message = "The reachability check for {Peer} could not dial back past TLS; no report sent")]
    private static partial void LogNoReport(ILogger logger, DeviceId peer);

    [LoggerMessage(EventId = 20014, Level = LogLevel.Warning, Message = "The reachability check for {Peer} failed")]
    private static partial void LogCheckFailed(ILogger logger, DeviceId peer, Exception exception);

    [LoggerMessage(EventId = 20015, Level = LogLevel.Warning, Message = "The reachability {Kind} check failed")]
    private static partial void LogRunnerFailed(ILogger logger, TestKind kind, Exception exception);

    private sealed record Check(ControlConnection Connection, RunId RunId, IPAddress Address, int DataPort, string LocalName, string PeerName);

    private sealed class IgnoredProgress : IProgress<RunSample>
    {
        public void Report(RunSample value)
        {
        }
    }
}

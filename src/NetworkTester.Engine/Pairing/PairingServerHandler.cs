using System.Net;
using System.Security.Cryptography;
using Microsoft.Extensions.Logging;
using NetworkTester.Domain;
using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Control;
using NetworkTester.Engine.Persistence;
using NetworkTester.Engine.Platform;
using NetworkTester.Engine.Security;
using NetworkTester.Protocol;
using NetworkTester.Protocol.Messages;
using NetworkTester.Protocol.Messages.Pairing;

namespace NetworkTester.Engine.Pairing;

/// <summary>
/// The Show-a-code side of protocol.md P-7 (steps 3–8) on a <c>pair</c> connection: CPace bound to both TLS
/// certificates and both Hello nonces, identities exchanged only after tagA verified, the dial-back (P-7.5), NAT
/// detection, then the pin and the Paired row. Nothing is stored unless the whole exchange succeeds.
/// </summary>
internal sealed partial class PairingServerHandler(
    PairingWindow window,
    IdentityProvider identity,
    PinnedCertificateValidator pins,
    IControlDialer dialer,
    IDeviceStore devices,
    IActivityLog activity,
    ILocalSystemInfo system,
    TimeProvider time,
    ILogger<PairingServerHandler> logger) : IControlConnectionHandler
{
    public string Purpose => ControlPurposes.Pair;

    public async Task HandleAsync(ControlConnection connection, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(connection);
        var hello = connection.RemoteHello ?? throw new InvalidOperationException("The connection has no Hello.");
        var from = connection.RemoteEndPoint.Address.ToString();
        if (hello.DeviceId == identity.Current.Id.Value)
        {
            // A peer can never carry this device's own id (the store refuses it): refused before anything is counted.
            LogExchangeFailed(logger, from, "the client claims this device's id");
            await connection.SendErrorAsync(ErrorCodes.IdentityMismatch, null, null, ct).ConfigureAwait(false);
            return;
        }

        var ticket = window.TryBegin(from, hello.DeviceName, out var refusal);
        if (ticket is null)
        {
            await connection.SendErrorAsync(refusal, null, null, ct).ConfigureAwait(false);
            return;
        }

        var succeeded = false;
        var failureHandled = false;
        using var budget = new CancellationTokenSource(NetworkTesterDefaults.PairingExchangeTimeout, time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(budget.Token, ct);
        try
        {
            var result = await ExchangeAsync(connection, hello, ticket, linked.Token, ct).ConfigureAwait(false);
            (succeeded, failureHandled) = (result.Succeeded, result.FailureHandled);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            LogExchangeFailed(logger, from, "timed out");
        }
        catch (IOException)
        {
            LogExchangeFailed(logger, from, "connection lost");
        }
        finally
        {
            if (!succeeded)
            {
                pins.RemovePending(connection.RemoteFingerprint);
                if (!failureHandled)
                {
                    window.Fail(ticket);
                }
            }
        }
    }

    /// <summary>
    /// Steps 3–8. <paramref name="ct"/> is the 15 s exchange budget; <paramref name="stop"/> is the listener's stop
    /// token, so the Activity row written after PairResult is not cut short by the budget.
    /// </summary>
    private async Task<ExchangeResult> ExchangeAsync(ControlConnection connection, HelloBody hello, PairingWindow.Ticket ticket, CancellationToken ct, CancellationToken stop)
    {
        var from = ticket.FromAddress;

        // Step 3: PairStart. From here on the exchange is a wrong try until tagA verifies (G12).
        var envelope = await connection.ReceiveAsync(ct).ConfigureAwait(false);
        if (envelope is null)
        {
            return ExchangeResult.Failed;
        }

        window.CountTry(ticket);
        if (!PairingWire.TryRead<PairStartBody>(envelope, MessageTypes.PairStart, out var start))
        {
            return await RefuseAsync(connection, ErrorCodes.BadMessage, from, "bad PairStart", ct).ConfigureAwait(false);
        }

        var clientId = new DeviceId(hello.DeviceId);
        var clientFingerprint = connection.RemoteFingerprint;
        var own = identity.Current;
        if (!CryptographicOperations.FixedTimeEquals(start!.AdA, PairingFrames.AssociatedData(clientId, clientFingerprint)))
        {
            return await RefuseAsync(connection, ErrorCodes.IdentityMismatch, from, "adA does not match the TLS identity", ct).ConfigureAwait(false);
        }

        var ci = PairingFrames.ChannelIdentifier(clientFingerprint, own.Fingerprint);
        var sid = PairingFrames.Sid(hello.Nonce, connection.LocalNonce!);
        var adB = PairingFrames.AssociatedData(own.Id, own.Fingerprint);
        using var cpace = CPaceSession.CreateResponder(ticket.Prs, ci, sid, adB);
        try
        {
            cpace.ReceivePeerShare(start.Ya, start.AdA);
        }
        catch (CryptographicException)
        {
            return await RefuseAsync(connection, ErrorCodes.BadMessage, from, "invalid CPace share", ct).ConfigureAwait(false);
        }

        // Step 4: PairChallenge.
        var tagB = new byte[CPaceConstants.HashBytes];
        cpace.WriteOwnTag(tagB);
        await connection.SendAsync(MessageTypes.PairChallenge, new PairChallengeBody(cpace.OwnShare.ToArray(), adB, tagB), null, ct).ConfigureAwait(false);

        // Step 5: PairConfirm.
        envelope = await connection.ReceiveAsync(ct).ConfigureAwait(false);
        if (envelope is null)
        {
            return ExchangeResult.Failed;
        }

        if (!PairingWire.TryRead<PairConfirmBody>(envelope, MessageTypes.PairConfirm, out var confirm))
        {
            return await RefuseAsync(connection, ErrorCodes.BadMessage, from, "bad PairConfirm", ct).ConfigureAwait(false);
        }

        if (!cpace.VerifyPeerTag(confirm!.TagA))
        {
            var triesLeft = window.Fail(ticket);
            LogWrongCode(logger, from, triesLeft);
            await connection.SendErrorAsync(ErrorCodes.WrongCode, null, triesLeft, ct).ConfigureAwait(false);
            return ExchangeResult.Handled;
        }

        window.Uncount(ticket);

        // Steps 6 and 7: identities, each checked against the TLS certificate (P-7.4).
        var local = await devices.GetLocalAsync(ct).ConfigureAwait(false) ?? throw new InvalidOperationException("The local device row is missing.");
        await connection.SendAsync(MessageTypes.PairIdentity, PairingFrames.Identity(local, system.Hostname, LocalHelloFactory.AppVersion, own.CertificateDer), null, ct).ConfigureAwait(false);
        envelope = await connection.ReceiveAsync(ct).ConfigureAwait(false);
        if (envelope is null)
        {
            return ExchangeResult.Failed;
        }

        if (!PairingWire.TryRead<PairIdentityBody>(envelope, MessageTypes.PairIdentity, out var client))
        {
            return await RefuseAsync(connection, ErrorCodes.BadMessage, from, "bad PairIdentity", ct).ConfigureAwait(false);
        }

        if (client!.DeviceId != hello.DeviceId || Fingerprint.FromCertificateDer(client.CertificateDer) != clientFingerprint)
        {
            return await RefuseAsync(connection, ErrorCodes.IdentityMismatch, from, "PairIdentity certificate is not the TLS certificate", ct).ConfigureAwait(false);
        }

        if (pins.IsDenied(clientFingerprint))
        {
            LogExchangeFailed(logger, from, "revoked identity");
            return ExchangeResult.Failed;
        }

        var (previous, claimsAnotherPeer) = await PairingPeerCheck.FindAsync(devices, clientId, clientFingerprint, ct).ConfigureAwait(false);
        if (claimsAnotherPeer)
        {
            return await RefuseAsync(connection, ErrorCodes.IdentityMismatch, from, "the device id belongs to another paired device", ct).ConfigureAwait(false);
        }

        // Step 8: the dial-back authenticates against a pending pin (G11), then NAT detection and PairResult.
        pins.AddPending(clientFingerprint, clientId, NetworkTesterDefaults.PairingPendingPinLifetime);
        var dialBack = await DialBackAsync(client, clientId, ct).ConfigureAwait(false);
        var observed = connection.RemoteEndPoint.Address;
        var viaNat = await IsViaNatAsync(observed, client.AdvertisedAddress, ct).ConfigureAwait(false);
        if (viaNat)
        {
            LogViaNat(logger, observed);
        }

        if (!window.TryCommit(ticket))
        {
            await connection.SendErrorAsync(ErrorCodes.PairingExpired, null, null, ct).ConfigureAwait(false);
            return ExchangeResult.Failed;
        }

        var peer = new PeerDevice(
            clientId,
            client.DeviceName,
            client.Hostname,
            AddressOf(client.AdvertisedAddress, client.ControlPort, observed),
            observed.ToString(),
            clientFingerprint,
            client.AppVersion,
            connection.ProtocolVersion,
            time.GetUtcNow(),
            system.UserName,
            dialBack == DialBackResult.Ok ? DialDirections.Both : DialDirections.PeerToThis,
            viaNat,
            null,
            null,
            null)
        {
            UtcOffsetMinutes = hello.UtcOffsetMinutes,
        };

        var canDial = dialBack == DialBackResult.Ok ? PairCanDial.Both : PairCanDial.ClientToServer;
        await CommitAsync(connection, peer, previous, new PairResultBody(dialBack, observed.ToString(), viaNat, canDial), ct).ConfigureAwait(false);

        // Paired on both sides from here: the window is told before the Activity row, which a store fault must not undo.
        window.Succeed(ticket, new PairedPeer(peer, viaNat));
        await activity.AppendAsync(PairingActivity.Paired(local.Name, peer, system.UserName, time.GetUtcNow()), stop).ConfigureAwait(false);
        LogPaired(logger, peer.Name, clientFingerprint.ShortForm, peer.DialDirections);
        return ExchangeResult.Done;
    }

    /// <summary>
    /// Stored and pinned BEFORE PairResult, so the client never pins a pairing this side failed to keep; undone when
    /// PairResult cannot be sent, so this side never keeps a pairing the client did not get.
    /// </summary>
    private async Task CommitAsync(ControlConnection connection, PeerDevice peer, PeerDevice? previous, PairResultBody result, CancellationToken ct)
    {
        var stored = false;
        try
        {
            await devices.UpsertPeerAsync(peer, ct).ConfigureAwait(false);
            stored = true;
            pins.Pin(peer.Fingerprint, peer.Id);
            await connection.SendAsync(MessageTypes.PairResult, result, null, ct).ConfigureAwait(false);
        }
        catch (Exception) when (stored)
        {
            await RollBackAsync(peer, previous).ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>A new peer is removed and unpinned; a re-paired one (same certificate, already pinned) gets its old row back.</summary>
    private async Task RollBackAsync(PeerDevice peer, PeerDevice? previous)
    {
        LogRolledBack(logger, peer.Name);
        if (previous is null)
        {
            pins.Unpin(peer.Fingerprint, deny: false);
            await devices.DeletePeerAsync(peer.Id, CancellationToken.None).ConfigureAwait(false);
        }
        else
        {
            await devices.UpsertPeerAsync(previous, CancellationToken.None).ConfigureAwait(false);
        }
    }

    /// <summary>The address to store: the advertised host (or the observed IP), with the port when it is not the default.</summary>
    private static string AddressOf(string advertised, int controlPort, IPAddress observed)
    {
        var host = PeerAddress.TryParse(advertised, controlPort, out var parsed) ? parsed! : new PeerAddress(observed.ToString(), controlPort);
        return host.ToDisplayText(NetworkTesterDefaults.ControlPort);
    }

    /// <summary>viaNat = the TLS source address is not one the client's advertised address resolves to (P-7.5).</summary>
    private static async Task<bool> IsViaNatAsync(IPAddress observed, string advertised, CancellationToken ct)
    {
        if (!PeerAddress.TryParse(advertised, NetworkTesterDefaults.ControlPort, out var address))
        {
            return false;
        }

        var resolved = await HostResolver.ResolveAsync(address!.Host, ct).ConfigureAwait(false);
        return resolved.Count > 0 && !resolved.Contains(AddressNormalizer.Normalize(observed));
    }

    private async Task<DialBackResult> DialBackAsync(PairIdentityBody client, DeviceId clientId, CancellationToken ct)
    {
        if (!PeerAddress.TryParse(client.AdvertisedAddress, client.ControlPort, out var address))
        {
            return DialBackResult.Skipped;
        }

        using var timeout = new CancellationTokenSource(NetworkTesterDefaults.PairingDialBackTimeout, time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, ct);
        try
        {
            var outcome = await dialer.DialAsync(
                new DialRequest(address!.Host, address.Port, ControlPurposes.Reachability, clientId, client.DeviceName), linked.Token).ConfigureAwait(false);
            if (outcome.Connection is not { } back)
            {
                LogDialBackFailed(logger, client.DeviceName, outcome.Failure);
                return DialBackResult.Failed;
            }

            await using (back.ConfigureAwait(false))
            {
                await back.SendAsync(MessageTypes.Bye, new ByeBody(ByeReason.Done), null, linked.Token).ConfigureAwait(false);
            }

            LogDialBack(logger, client.DeviceName, "ok");
            return DialBackResult.Ok;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            LogDialBack(logger, client.DeviceName, "timed out");
            return DialBackResult.Failed;
        }
        catch (IOException)
        {
            LogDialBack(logger, client.DeviceName, "connection lost");
            return DialBackResult.Failed;
        }
    }

    private async Task<ExchangeResult> RefuseAsync(ControlConnection connection, string code, string from, string why, CancellationToken ct)
    {
        LogExchangeFailed(logger, from, why);
        await connection.SendErrorAsync(code, null, null, ct).ConfigureAwait(false);
        return ExchangeResult.Failed;
    }

    [LoggerMessage(EventId = 7060, Level = LogLevel.Information, Message = "Pairing from {From} failed: {Why}")]
    private static partial void LogExchangeFailed(ILogger logger, string from, string why);

    [LoggerMessage(EventId = 7061, Level = LogLevel.Information, Message = "Pairing from {From}: wrong code, {TriesLeft} tries left")]
    private static partial void LogWrongCode(ILogger logger, string from, int triesLeft);

    [LoggerMessage(EventId = 7062, Level = LogLevel.Information, Message = "Paired with {Name}, fingerprint {Fingerprint}, directions {Directions}")]
    private static partial void LogPaired(ILogger logger, string name, string fingerprint, DialDirections directions);

    [LoggerMessage(EventId = 7063, Level = LogLevel.Information, Message = "Pairing dial-back to {Name}: {Result}")]
    private static partial void LogDialBack(ILogger logger, string name, string result);

    [LoggerMessage(EventId = 7065, Level = LogLevel.Information, Message = "Pairing dial-back to {Name} failed: {Failure}")]
    private static partial void LogDialBackFailed(ILogger logger, string name, DialFailure? failure);

    [LoggerMessage(EventId = 7066, Level = LogLevel.Information, Message = "Pairing with {Name} did not complete after it was stored: undone")]
    private static partial void LogRolledBack(ILogger logger, string name);

    [LoggerMessage(EventId = 7064, Level = LogLevel.Information, Message = "The pairing device reached this one from {Observed}, not an address it advertises (NAT)")]
    private static partial void LogViaNat(ILogger logger, IPAddress observed);

    private sealed record ExchangeResult(bool Succeeded, bool FailureHandled)
    {
        public static ExchangeResult Failed { get; } = new(false, false);

        /// <summary>A wrong code: the window was already told.</summary>
        public static ExchangeResult Handled { get; } = new(false, true);

        public static ExchangeResult Done { get; } = new(true, false);
    }
}

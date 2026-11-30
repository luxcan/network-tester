using System.Security.Cryptography;
using Microsoft.Extensions.Logging;
using NetworkTester.Domain;
using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Control;
using NetworkTester.Engine.Persistence;
using NetworkTester.Engine.Platform;
using NetworkTester.Engine.Security;
using NetworkTester.Protocol;
using NetworkTester.Protocol.Framing;
using NetworkTester.Protocol.Messages;
using NetworkTester.Protocol.Messages.Pairing;

namespace NetworkTester.Engine.Pairing;

/// <summary>
/// The Enter-a-code side of protocol.md P-7: dial with purpose <c>pair</c>, CPace as the initiator, verify the
/// server's identity against its TLS certificate, a pending pin for the dial-back (G11), then pin and record on
/// <c>PairResult</c>. The typed code lives as ASCII bytes zeroed in <c>finally</c> (G10). Nothing is stored on failure.
/// </summary>
internal sealed partial class PairingClient(
    IdentityProvider identity,
    PinnedCertificateValidator pins,
    IControlDialer dialer,
    IDeviceStore devices,
    IActivityLog activity,
    ILocalSystemInfo system,
    TimeProvider time,
    ILogger<PairingClient> logger)
{
    public async Task<PairingOutcome> PairAsync(string address, string code, CancellationToken ct)
    {
        var digits = PairingCode.Normalise(code);
        if (digits is null)
        {
            return Fail(PairingFailure.InvalidInput, PairingTexts.InvalidCode);
        }

        var local = await devices.GetLocalAsync(ct).ConfigureAwait(false) ?? throw new InvalidOperationException("The local device row is missing.");
        if (!PeerAddress.TryParse(address, local.ControlPort, out var target))
        {
            return Fail(PairingFailure.InvalidInput, PairingTexts.InvalidAddress);
        }

        var addressText = target!.ToDisplayText(local.ControlPort);
        var prs = PairingFrames.Prs(digits);
        using var budget = new CancellationTokenSource(NetworkTesterDefaults.PairingExchangeTimeout, time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(budget.Token, ct);
        ControlConnection? connection = null;
        Fingerprint? pending = null;
        var succeeded = false;
        try
        {
            var dialled = await dialer.DialAsync(
                new DialRequest(target.Host, target.Port, ControlPurposes.Pair, null, addressText, local.InterfaceAddress), linked.Token).ConfigureAwait(false);
            if (dialled.Connection is null)
            {
                return FromDial(dialled, addressText);
            }

            connection = dialled.Connection;
            var outcome = await ExchangeAsync(connection, local, target, addressText, prs, fingerprint => pending = fingerprint, linked.Token).ConfigureAwait(false);
            succeeded = outcome is PairingOutcome.Succeeded;
            return outcome;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return Fail(PairingFailure.Cancelled, PairingTexts.Cancelled);
        }
        catch (OperationCanceledException)
        {
            return Fail(PairingFailure.TimedOut, PairingTexts.StoppedAnswering(addressText));
        }
        catch (IOException)
        {
            // The server may answer (PairingBusy, PairingClosed) and close before this side's next frame is written:
            // its Error is still buffered on the closed connection.
            return FromError(connection is null ? null : await BufferedErrorAsync(connection).ConfigureAwait(false), addressText);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(prs);
            if (!succeeded && pending is { } fingerprint)
            {
                pins.RemovePending(fingerprint);
            }

            if (connection is not null)
            {
                await connection.CloseAsync(CancellationToken.None).ConfigureAwait(false);
            }
        }
    }

    private static PairingOutcome.Failed FromDial(DialOutcome dialled, string addressText) => dialled.Failure switch
    {
        DialFailure.DnsFailed => Fail(PairingFailure.DnsFailed, dialled.FailureText!),
        DialFailure.NoRoute => Fail(PairingFailure.NoRoute, dialled.FailureText!),
        DialFailure.Refused => Fail(PairingFailure.Refused, dialled.FailureText!),
        DialFailure.TimedOut => Fail(PairingFailure.TimedOut, dialled.FailureText!),
        DialFailure.VersionMismatch => Fail(PairingFailure.VersionMismatch, dialled.FailureText!),
        DialFailure.TooManyConnections => Fail(PairingFailure.Busy, dialled.FailureText!),

        // An unknown certificate is dropped at TLS when no window is open (G5): it reads as "not pairing".
        _ => Fail(PairingFailure.NotPairing, PairingTexts.NotPairing(addressText)),
    };

    private static PairingOutcome.Failed FromError(ErrorBody? error, string addressText) => error?.Code switch
    {
        ErrorCodes.WrongCode => new PairingOutcome.Failed(PairingFailure.WrongCode, PairingTexts.WrongCode(error.TriesLeft ?? 0), error.TriesLeft ?? 0),
        ErrorCodes.PairingBusy => Fail(PairingFailure.Busy, PairingTexts.Busy(addressText)),
        ErrorCodes.IdentityMismatch => Fail(PairingFailure.IdentityMismatch, PairingTexts.IdentityMismatch(addressText)),
        _ => Fail(PairingFailure.NotPairing, PairingTexts.NotPairing(addressText)),
    };

    private static PairingOutcome.Failed Fail(PairingFailure failure, string text) => new(failure, text, null);

    /// <summary>The first Error among the frames received before the connection closed, if any.</summary>
    private static async Task<ErrorBody?> BufferedErrorAsync(ControlConnection connection)
    {
        await connection.CloseAsync(CancellationToken.None).ConfigureAwait(false);
        while (await connection.ReceiveAsync(CancellationToken.None).ConfigureAwait(false) is { } envelope)
        {
            if (PairingWire.ReadError(envelope) is { } error)
            {
                return error;
            }
        }

        return null;
    }

    private async Task<PairingOutcome> ExchangeAsync(
        ControlConnection connection, LocalDevice local, PeerAddress target, string addressText, byte[] prs, Action<Fingerprint> onPending, CancellationToken ct)
    {
        var own = identity.Current;
        var ack = connection.RemoteHelloAck ?? throw new InvalidOperationException("The connection has no HelloAck.");
        var serverId = new DeviceId(ack.DeviceId);
        var serverFingerprint = connection.RemoteFingerprint;
        var adA = PairingFrames.AssociatedData(own.Id, own.Fingerprint);
        var ci = PairingFrames.ChannelIdentifier(own.Fingerprint, serverFingerprint);
        var sid = PairingFrames.Sid(connection.LocalNonce!, ack.Nonce);
        using var cpace = CPaceSession.CreateInitiator(prs, ci, sid, adA);

        // Steps 3 and 4.
        await connection.SendAsync(MessageTypes.PairStart, new PairStartBody(cpace.OwnShare.ToArray(), adA), null, ct).ConfigureAwait(false);
        var envelope = await connection.ReceiveAsync(ct).ConfigureAwait(false);
        if (envelope is null || !PairingWire.TryRead<PairChallengeBody>(envelope, MessageTypes.PairChallenge, out var challenge))
        {
            return await RefusedAsync(connection, envelope, addressText, ct).ConfigureAwait(false);
        }

        if (!CryptographicOperations.FixedTimeEquals(challenge!.AdB, PairingFrames.AssociatedData(serverId, serverFingerprint)))
        {
            return await MismatchAsync(connection, addressText, "adB does not match the TLS identity", ct).ConfigureAwait(false);
        }

        try
        {
            cpace.ReceivePeerShare(challenge.Yb, challenge.AdB);
        }
        catch (CryptographicException)
        {
            await connection.SendErrorAsync(ErrorCodes.BadMessage, null, null, ct).ConfigureAwait(false);
            return Fail(PairingFailure.IdentityMismatch, PairingTexts.IdentityMismatch(addressText));
        }

        // Step 5: always confirm, so the server records the try and says how many are left (P-7.2).
        var tagBVerified = cpace.VerifyPeerTag(challenge.TagB);
        var tagA = new byte[CPaceConstants.HashBytes];
        cpace.WriteOwnTag(tagA);
        await connection.SendAsync(MessageTypes.PairConfirm, new PairConfirmBody(tagA), null, ct).ConfigureAwait(false);
        envelope = await connection.ReceiveAsync(ct).ConfigureAwait(false);
        // A wrong code shows up here as Error{WrongCode, triesLeft}; a PairIdentity after a bad tagB is refused too.
        if (envelope is null || !tagBVerified || !PairingWire.TryRead<PairIdentityBody>(envelope, MessageTypes.PairIdentity, out var server))
        {
            return await RefusedAsync(connection, envelope, addressText, ct).ConfigureAwait(false);
        }

        // Step 6: the server's identity must be its TLS certificate (P-7.4).
        if (server!.DeviceId != ack.DeviceId || Fingerprint.FromCertificateDer(server.CertificateDer) != serverFingerprint)
        {
            return await MismatchAsync(connection, addressText, "PairIdentity certificate is not the TLS certificate", ct).ConfigureAwait(false);
        }

        var (_, claimsAnotherPeer) = await PairingPeerCheck.FindAsync(devices, serverId, serverFingerprint, ct).ConfigureAwait(false);
        if (claimsAnotherPeer)
        {
            return await MismatchAsync(connection, addressText, "the device id belongs to another paired device", ct).ConfigureAwait(false);
        }

        // Step 7: the pending pin lets the server's dial-back in (G11).
        pins.AddPending(serverFingerprint, serverId, NetworkTesterDefaults.PairingPendingPinLifetime);
        onPending(serverFingerprint);
        await connection.SendAsync(MessageTypes.PairIdentity, PairingFrames.Identity(local, system.Hostname, LocalHelloFactory.AppVersion, own.CertificateDer), null, ct).ConfigureAwait(false);

        // Step 8.
        envelope = await connection.ReceiveAsync(ct).ConfigureAwait(false);
        if (envelope is null || !PairingWire.TryRead<PairResultBody>(envelope, MessageTypes.PairResult, out var result))
        {
            return await RefusedAsync(connection, envelope, addressText, ct).ConfigureAwait(false);
        }

        var peer = new PeerDevice(
            serverId,
            server.DeviceName,
            server.Hostname,
            target.ToDisplayText(NetworkTesterDefaults.ControlPort),
            connection.RemoteEndPoint.Address.ToString(),
            serverFingerprint,
            server.AppVersion,
            connection.ProtocolVersion,
            time.GetUtcNow(),
            system.UserName,
            result!.CanDial == PairCanDial.Both ? DialDirections.Both : DialDirections.ThisToPeer,
            result.ViaNat,
            null,
            null,
            null)
        {
            UtcOffsetMinutes = ack.UtcOffsetMinutes,
        };
        // The server has stored and pinned this device: neither Stop nor the budget may now leave this side reporting a
        // failure for a pairing it then keeps, so the rest runs to completion.
        await devices.UpsertPeerAsync(peer, CancellationToken.None).ConfigureAwait(false);
        pins.Pin(serverFingerprint, serverId);
        await activity.AppendAsync(PairingActivity.Paired(local.Name, peer, system.UserName, time.GetUtcNow()), CancellationToken.None).ConfigureAwait(false);
        LogPaired(logger, peer.Name, serverFingerprint.ShortForm, peer.DialDirections, result.ViaNat);
        return new PairingOutcome.Succeeded(new PairedPeer(peer, result.ViaNat));
    }

    /// <summary>The server answered with an Error (or closed, or sent something else) instead of the next step.</summary>
    private async Task<PairingOutcome> RefusedAsync(ControlConnection connection, Envelope? envelope, string addressText, CancellationToken ct)
    {
        var error = envelope is null ? null : PairingWire.ReadError(envelope);
        if (envelope is not null && error is null)
        {
            await connection.SendErrorAsync(ErrorCodes.BadMessage, null, null, ct).ConfigureAwait(false);
        }

        LogFailed(logger, addressText, error?.Code ?? (envelope is null ? "closed" : "unexpected frame"));
        return FromError(error, addressText);
    }

    private async Task<PairingOutcome> MismatchAsync(ControlConnection connection, string addressText, string why, CancellationToken ct)
    {
        LogFailed(logger, addressText, why);
        await connection.SendErrorAsync(ErrorCodes.IdentityMismatch, null, null, ct).ConfigureAwait(false);
        return Fail(PairingFailure.IdentityMismatch, PairingTexts.IdentityMismatch(addressText));
    }

    [LoggerMessage(EventId = 7070, Level = LogLevel.Information, Message = "Pairing with {Address} failed: {Why}")]
    private static partial void LogFailed(ILogger logger, string address, string why);

    [LoggerMessage(EventId = 7071, Level = LogLevel.Information, Message = "Paired with {Name}, fingerprint {Fingerprint}, directions {Directions}, NAT {ViaNat}")]
    private static partial void LogPaired(ILogger logger, string name, string fingerprint, DialDirections directions, bool viaNat);
}

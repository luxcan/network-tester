using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.Time.Testing;
using NetworkTester.Domain;
using NetworkTester.Domain.Activity;
using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Control;
using NetworkTester.Engine.Pairing;
using NetworkTester.Engine.Security;
using NetworkTester.Engine.Tests.Support.Control;
using NetworkTester.Protocol;
using NetworkTester.Protocol.Messages;
using NetworkTester.Protocol.Messages.Pairing;
using NetworkTester.Protocol.Serialization;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Pairing;

public sealed class PairingServiceTests
{
    private readonly FakeTimeProvider _time = TestTimes.NewFakeTime();

    [Fact]
    public async Task PairingService_NoWindowOpened_WindowIsOff()
    {
        await using var server = await TestDevice.StartAsync("HQ", _time);

        server.Pairing.Window.Should().BeOfType<PairingWindowState.Off>();
        server.Pins.PairingWindowOpen.Should().BeFalse();
    }

    [Fact]
    public async Task PairingService_OpenWindow_EightDigitCodeValidTenMinutes()
    {
        await using var server = await TestDevice.StartAsync("HQ", _time);

        var code = await server.Pairing.OpenWindowAsync(CancellationToken.None);

        code.Digits.Should().MatchRegex("^[0-9]{8}$");
        code.DisplayText.Should().Be(code.Digits[..4] + " " + code.Digits[4..]);
        code.ExpiresUtc.Should().Be(TestTimes.Start + TimeSpan.FromMinutes(10));
        code.Address.Should().Be("127.0.0.1");
        code.ControlPort.Should().Be(server.Port);
        code.AddressText.Should().Be("127.0.0.1:" + server.Port);
        code.ToString().Should().Be("PairingCode(****)");
        server.Pairing.Window.Should().Be(new PairingWindowState.Waiting(code));
        server.Pins.PairingWindowOpen.Should().BeTrue();
    }

    [Fact]
    public async Task PairingService_NewCode_ReplacesOldCode()
    {
        await using var server = await TestDevice.StartAsync("HQ", _time);
        await using var client = await TestDevice.StartAsync("Branch-02", _time);
        var old = await server.Pairing.OpenWindowAsync(CancellationToken.None);
        var fresh = await server.Pairing.OpenWindowAsync(CancellationToken.None);
        if (fresh.Digits == old.Digits)
        {
            fresh = await server.Pairing.OpenWindowAsync(CancellationToken.None);
        }

        var outcome = await client.PairWithAsync(server, old.Digits);

        outcome.Should().BeOfType<PairingOutcome.Failed>().Which.Failure.Should().Be(PairingFailure.WrongCode);
        client.Devices.Peers.Should().BeEmpty();
        server.Devices.Peers.Should().BeEmpty();
    }

    [Fact]
    public async Task PairAsync_CorrectCode_BothSidesPinAndRecordPaired()
    {
        _time.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("site+8", TimeSpan.FromHours(8), "site+8", "site+8"));
        await using var server = await TestDevice.StartAsync("HQ", _time);
        await using var client = await TestDevice.StartAsync("Branch-03", _time, new TestDeviceOptions { UserName = "r.singh" });
        var code = await server.Pairing.OpenWindowAsync(CancellationToken.None);

        var outcome = await client.PairWithAsync(server, code.DisplayText);
        await server.WaitForWindowAsync(w => w is PairingWindowState.Paired);

        var paired = outcome.Should().BeOfType<PairingOutcome.Succeeded>().Subject.Peer;
        paired.Peer.Name.Should().Be("HQ");
        paired.Peer.AppVersion.Should().Be("1.0.0");
        paired.Peer.Fingerprint.Should().Be(server.Identity.Fingerprint);
        paired.Peer.PairedBy.Should().Be("r.singh");
        client.Devices.Peers.Should().ContainSingle().Which.Fingerprint.Should().Be(server.Identity.Fingerprint);
        var stored = server.Devices.Peers.Should().ContainSingle().Subject;
        stored.Id.Should().Be(client.Identity.Id);
        stored.Fingerprint.Should().Be(client.Identity.Fingerprint);
        stored.Name.Should().Be("Branch-03");
        stored.PairedBy.Should().Be("a.lee");
        stored.UtcOffsetMinutes.Should().Be(480, "the Hello's offset is kept for Copy summary (PRP 19)");
        paired.Peer.UtcOffsetMinutes.Should().Be(480, "the HelloAck's offset too");
        server.Pins.Classify(client.Identity.Fingerprint).Should().Be(new CertificateVerdict.Pinned(client.Identity.Id));
        client.Pins.Classify(server.Identity.Fingerprint).Should().Be(new CertificateVerdict.Pinned(server.Identity.Id));

        var serverRow = server.Activity.Entries.Should().ContainSingle(e => e.Kind == ActivityKind.Paired).Subject;
        serverRow.EventText.Should().Be("Paired");
        serverRow.DevicesText.Should().Be("HQ ↔ Branch-03");
        serverRow.StartedByText.Should().Be("a.lee");
        serverRow.GrantedText.Should().Be("Fingerprint " + client.Identity.Fingerprint.ShortForm);
        serverRow.VolumeBytes.Should().BeNull();
        serverRow.OutcomeText.Should().Be("Paired");
        serverRow.OutcomeTone.Should().Be(OutcomeTone.Normal);
        var clientRow = client.Activity.Entries.Should().ContainSingle(e => e.Kind == ActivityKind.Paired).Subject;
        clientRow.DevicesText.Should().Be("Branch-03 ↔ HQ");
        clientRow.GrantedText.Should().Be("Fingerprint " + server.Identity.Fingerprint.ShortForm);
        server.Pairing.Window.Should().BeOfType<PairingWindowState.Paired>().Which.Peer.Peer.Id.Should().Be(client.Identity.Id);
        server.Pins.PairingWindowOpen.Should().BeFalse("the code is single use");

        // After pairing, the pins admit an authenticated connection.
        var later = await client.DialAsync(server, ControlPurposes.Reachability);
        await using var connection = later.Connection!;
        later.Succeeded.Should().BeTrue(later.FailureText);
    }

    [Fact]
    public async Task PairAsync_CodeUsedOnce_SecondPairingRefused()
    {
        await using var server = await TestDevice.StartAsync("HQ", _time);
        await using var first = await TestDevice.StartAsync("Branch-02", _time);
        await using var second = await TestDevice.StartAsync("Branch-03", _time);
        var code = await server.Pairing.OpenWindowAsync(CancellationToken.None);
        (await first.PairWithAsync(server, code.Digits)).Should().BeOfType<PairingOutcome.Succeeded>();
        await server.WaitForWindowAsync(w => w is PairingWindowState.Paired);

        var outcome = await second.PairWithAsync(server, code.Digits);

        outcome.Should().Be(new PairingOutcome.Failed(
            PairingFailure.NotPairing, server.Address + " is not pairing right now, or its code expired. Ask for a new code.", null));
        server.Devices.Peers.Should().ContainSingle();
    }

    [Fact]
    public async Task PairAsync_WrongCode_ReturnsTextWithFourTriesLeft()
    {
        await using var server = await TestDevice.StartAsync("HQ", _time);
        await using var client = await TestDevice.StartAsync("Branch-02", _time);
        var code = await server.Pairing.OpenWindowAsync(CancellationToken.None);

        var outcome = await client.PairWithAsync(server, WrongCode(code));

        outcome.Should().Be(new PairingOutcome.Failed(
            PairingFailure.WrongCode, "The code did not match. Check the 8 digits with the other person and press Pair again (4 tries left).", 4));
        (await server.WaitForWindowAsync(w => w is PairingWindowState.WrongTry))
            .Should().Be(new PairingWindowState.WrongTry(code, "127.0.0.1", 4));
        server.Devices.Peers.Should().BeEmpty();
        client.Devices.Peers.Should().BeEmpty();
        server.Pins.PairingWindowOpen.Should().BeTrue();
    }

    [Fact]
    public async Task PairAsync_FiveWrongCodes_ClosesWindow()
    {
        await using var server = await TestDevice.StartAsync("HQ", _time);
        await using var client = await TestDevice.StartAsync("Branch-02", _time);
        var code = await server.Pairing.OpenWindowAsync(CancellationToken.None);
        var triesLeft = new List<int?>();

        for (var i = 0; i < 5; i++)
        {
            var outcome = (PairingOutcome.Failed)await client.PairWithAsync(server, WrongCode(code));
            triesLeft.Add(outcome.TriesLeft);
        }

        var sixth = await client.PairWithAsync(server, code.Digits);

        triesLeft.Should().Equal(4, 3, 2, 1, 0);
        server.Pairing.Window.Should().Be(new PairingWindowState.Closed(5));
        sixth.Should().BeOfType<PairingOutcome.Failed>().Which.Failure.Should().Be(PairingFailure.NotPairing);
        server.Devices.Peers.Should().BeEmpty();
    }

    [Fact]
    public async Task PairAsync_ClientAbortsAfterChallenge_CountsAsWrongTry()
    {
        await using var server = await TestDevice.StartAsync("HQ", _time);
        await using var client = await TestDevice.StartAsync("Branch-02", _time);
        var code = await server.Pairing.OpenWindowAsync(CancellationToken.None);
        var dial = await client.DialAsync(server, ControlPurposes.Pair);
        await using (var connection = dial.Connection!)
        {
            var own = client.Identity;
            var adA = PairingFrames.AssociatedData(own.Id, own.Fingerprint);
            using var cpace = CPaceSession.CreateInitiator(
                PairingFrames.Prs(WrongCode(code)), PairingFrames.ChannelIdentifier(own.Fingerprint, connection.RemoteFingerprint),
                PairingFrames.Sid(connection.LocalNonce!, connection.RemoteHelloAck!.Nonce), adA);
            await connection.SendAsync(MessageTypes.PairStart, new PairStartBody(cpace.OwnShare.ToArray(), adA), null, CancellationToken.None);
            var challenge = await AsyncAssert.CompletesAsync(connection.ReceiveAsync(CancellationToken.None).AsTask());
            challenge!.Type.Should().Be(MessageTypes.PairChallenge, "a client can test its guess against tagB here, then abort (G12)");
        }

        var state = await server.WaitForWindowAsync(w => w is PairingWindowState.WrongTry);

        state.Should().Be(new PairingWindowState.WrongTry(code, "127.0.0.1", 4));
    }

    [Fact]
    public async Task PairAsync_ConcurrentSecondClient_ReturnsBusy()
    {
        await using var server = await TestDevice.StartAsync("HQ", _time);
        await using var first = await TestDevice.StartAsync("Branch-02", _time);
        await using var second = await TestDevice.StartAsync("Branch-03", _time);
        var code = await server.Pairing.OpenWindowAsync(CancellationToken.None);
        var holding = await first.DialAsync(server, ControlPurposes.Pair);
        await using var connection = holding.Connection!;
        (await server.WaitForWindowAsync(w => w is PairingWindowState.Contact))
            .Should().Be(new PairingWindowState.Contact(code, "127.0.0.1", "Branch-02"));

        var outcome = await second.PairWithAsync(server, code.Digits);

        outcome.Should().Be(new PairingOutcome.Failed(
            PairingFailure.Busy, server.Address + " is pairing with another device right now. Try again in a minute.", null));
    }

    [Fact]
    public async Task PairAsync_AfterTenMinutes_ReturnsNotPairingAndWindowExpired()
    {
        await using var server = await TestDevice.StartAsync("HQ", _time);
        await using var client = await TestDevice.StartAsync("Branch-02", _time);
        var code = await server.Pairing.OpenWindowAsync(CancellationToken.None);

        _time.Advance(NetworkTesterDefaults.PairingCodeLifetime);
        var outcome = await client.PairWithAsync(server, code.Digits);

        server.Pairing.Window.Should().BeOfType<PairingWindowState.Expired>();
        server.Pins.PairingWindowOpen.Should().BeFalse();
        outcome.Should().BeOfType<PairingOutcome.Failed>().Which.Text
            .Should().Be(server.Address + " is not pairing right now, or its code expired. Ask for a new code.");
    }

    [Fact]
    public async Task PairAsync_MitmTerminatingTls_FailsAndPinsNothing()
    {
        await using var server = await TestDevice.StartAsync("HQ", _time);
        await using var client = await TestDevice.StartAsync("Branch-02", _time);
        await using var attacker = await TestIdentity.CreateAsync();
        var code = await server.Pairing.OpenWindowAsync(CancellationToken.None);
        await using var proxy = TlsTerminatingProxy.Start(attacker.Identity, server.Port);

        var outcome = await AsyncAssert.CompletesAsync(client.Pairing.PairAsync("127.0.0.1:" + proxy.Port, code.Digits, CancellationToken.None));
        var serverState = await server.WaitForWindowAsync(w => w is PairingWindowState.WrongTry);

        outcome.Should().BeOfType<PairingOutcome.Failed>().Which.Failure.Should().BeOneOf(PairingFailure.IdentityMismatch, PairingFailure.WrongCode);
        serverState.Should().BeOfType<PairingWindowState.WrongTry>("the server's CPace failed too, and it counts as a try");
        client.Devices.Peers.Should().BeEmpty();
        server.Devices.Peers.Should().BeEmpty();
        client.Activity.Entries.Should().BeEmpty();
        server.Activity.Entries.Should().BeEmpty();
        client.Pins.Classify(attacker.Identity.Fingerprint).Should().BeOfType<CertificateVerdict.Unknown>();
        server.Pins.PairingWindowOpen.Should().BeTrue();
    }

    [Fact]
    public async Task PairAsync_ServerIdentityCertificateNotTlsCertificate_ReturnsIdentityMismatch()
    {
        const string code = "48291375";
        await using var foreign = await TestIdentity.CreateAsync();
        TestDevice? server = null;
        var handler = new TamperingPairHandler(code, () => server!.Identity, foreign.Identity.CertificateDer);
        server = await TestDevice.StartAsync("Branch-02", _time, new TestDeviceOptions { ExtraHandlers = [handler] });
        await using var disposeServer = server;
        await using var client = await TestDevice.StartAsync("HQ", _time);
        server.Pins.PairingWindowOpen = true;

        var outcome = await client.PairWithAsync(server, code);

        outcome.Should().Be(new PairingOutcome.Failed(
            PairingFailure.IdentityMismatch,
            server.Address + " sent an identity that does not match its secure connection. Nothing was saved. Ask for a new code and try again.",
            null));
        client.Devices.Peers.Should().BeEmpty();
        client.Pins.Classify(server.Identity.Fingerprint).Should().BeOfType<CertificateVerdict.Unknown>("no pending pin is left behind");
    }

    [Fact]
    public async Task PairAsync_DeniedIdentityInsideOpenWindow_DroppedSilently()
    {
        await using var server = await TestDevice.StartAsync("HQ", _time);
        await using var client = await TestDevice.StartAsync("Branch-02", _time);
        var code = await server.Pairing.OpenWindowAsync(CancellationToken.None);
        server.Pins.Pin(client.Identity.Fingerprint, client.Identity.Id);
        server.Pins.Unpin(client.Identity.Fingerprint, deny: true);

        var outcome = await client.PairWithAsync(server, code.Digits);

        outcome.Should().BeOfType<PairingOutcome.Failed>().Which.Failure.Should().Be(PairingFailure.NotPairing);
        server.Pairing.Window.Should().Be(new PairingWindowState.Waiting(code), "a revoked identity never reaches the window");
        server.Devices.Peers.Should().BeEmpty();
    }

    [Fact]
    public async Task PairAsync_DialBackSucceeds_DialDirectionsBoth()
    {
        await using var server = await TestDevice.StartAsync("HQ", _time);
        await using var client = await TestDevice.StartAsync("Branch-02", _time);
        var code = await server.Pairing.OpenWindowAsync(CancellationToken.None);

        var outcome = (PairingOutcome.Succeeded)await client.PairWithAsync(server, code.Digits);
        await server.WaitForWindowAsync(w => w is PairingWindowState.Paired);

        outcome.Peer.Peer.DialDirections.Should().Be(DialDirections.Both);
        outcome.Peer.ViaNat.Should().BeFalse();
        server.Devices.Peers.Should().ContainSingle().Which.DialDirections.Should().Be(DialDirections.Both);
    }

    [Fact]
    public async Task PairAsync_DialBackFails_ClientToServerOnly()
    {
        await using var server = await TestDevice.StartAsync("HQ", _time);
        await using var client = await TestDevice.StartAsync("Branch-02", _time);
        var code = await server.Pairing.OpenWindowAsync(CancellationToken.None);
        await client.Listener.StopAsync();

        var outcome = (PairingOutcome.Succeeded)await client.PairWithAsync(server, code.Digits);
        await server.WaitForWindowAsync(w => w is PairingWindowState.Paired);

        outcome.Peer.Peer.DialDirections.Should().Be(DialDirections.ThisToPeer);
        server.Devices.Peers.Should().ContainSingle().Which.DialDirections.Should().Be(DialDirections.PeerToThis);
    }

    [Fact]
    public async Task PairAsync_SourceAddressDiffersFromAdvertised_ReportsViaNat()
    {
        await using var server = await TestDevice.StartAsync("HQ", _time);
        await using var client = await TestDevice.StartAsync(
            "Branch-02", _time, new TestDeviceOptions { InterfaceAddress = "127.0.0.2", AdvertisedAddress = "127.0.0.1" });
        var code = await server.Pairing.OpenWindowAsync(CancellationToken.None);

        var outcome = (PairingOutcome.Succeeded)await client.PairWithAsync(server, code.Digits);
        await server.WaitForWindowAsync(w => w is PairingWindowState.Paired);

        outcome.Peer.ViaNat.Should().BeTrue();
        var stored = server.Devices.Peers.Should().ContainSingle().Subject;
        stored.ViaNat.Should().BeTrue();
        stored.LastResolvedAddress.Should().Be("127.0.0.2");
        server.Pairing.Window.Should().BeOfType<PairingWindowState.Paired>().Which.Peer.ViaNat.Should().BeTrue();
    }

    [Fact]
    public async Task PairAsync_StopPressed_ReturnsCancelledAndStoresNothing()
    {
        await using var client = await TestDevice.StartAsync("Branch-02", _time);
        using var silent = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        silent.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        silent.Listen(1);
        using var stop = new CancellationTokenSource();
        var accepted = silent.AcceptAsync();

        var pairing = client.Pairing.PairAsync("127.0.0.1:" + ((IPEndPoint)silent.LocalEndPoint!).Port, "4829 1375", stop.Token);
        using var held = await AsyncAssert.CompletesAsync(accepted);
        await stop.CancelAsync();
        var outcome = await AsyncAssert.CompletesAsync(pairing);

        outcome.Should().Be(new PairingOutcome.Failed(PairingFailure.Cancelled, "Pairing stopped.", null));
        client.Devices.Peers.Should().BeEmpty();
        client.Activity.Entries.Should().BeEmpty();
    }

    [Theory]
    [InlineData("1234567")]
    [InlineData("abcdefgh")]
    [InlineData("123456789")]
    [InlineData("")]
    public async Task PairAsync_InvalidCode_ReturnsInvalidInputWithoutDialling(string code)
    {
        var connector = new CountingConnector();
        await using var client = await TestDevice.StartAsync("Branch-02", _time, new TestDeviceOptions { Connector = connector });

        var outcome = await AsyncAssert.CompletesAsync(client.Pairing.PairAsync("10.20.0.5", code, CancellationToken.None));

        outcome.Should().Be(new PairingOutcome.Failed(PairingFailure.InvalidInput, "Enter the 8 digits shown on the other device.", null));
        connector.Calls.Should().Be(0);
    }

    [Fact]
    public async Task PairAsync_InvalidAddress_ReturnsInvalidInputWithoutDialling()
    {
        var connector = new CountingConnector();
        await using var client = await TestDevice.StartAsync("Branch-02", _time, new TestDeviceOptions { Connector = connector });

        var outcome = await AsyncAssert.CompletesAsync(client.Pairing.PairAsync("10.20.0.5:0", "48291375", CancellationToken.None));

        outcome.Should().BeOfType<PairingOutcome.Failed>().Which.Failure.Should().Be(PairingFailure.InvalidInput);
        connector.Calls.Should().Be(0);
    }

    [Fact]
    public async Task PairAsync_ClosedPort_ReturnsDialText()
    {
        await using var client = await TestDevice.StartAsync("Branch-02", _time);
        int closedPort;
        using (var reservation = Support.Net.PortReservation.ReserveTcp())
        {
            closedPort = reservation.Port;
        }

        var outcome = await client.Pairing.PairAsync("127.0.0.1:" + closedPort, "48291375", CancellationToken.None);

        outcome.Should().Be(new PairingOutcome.Failed(PairingFailure.Refused, "Network Tester is not running there.", null));
    }

    [Fact]
    public async Task PairingBodies_MalformedPairStartOnTheWire_RepliesBadMessageAndCountsATry()
    {
        await using var server = await TestDevice.StartAsync("HQ", _time);
        await using var client = await TestDevice.StartAsync("Branch-02", _time);
        var code = await server.Pairing.OpenWindowAsync(CancellationToken.None);
        var dial = await client.DialAsync(server, ControlPurposes.Pair);
        await using var connection = dial.Connection!;
        var adA = PairingFrames.AssociatedData(client.Identity.Id, client.Identity.Fingerprint);

        await connection.SendAsync(MessageTypes.PairStart, new PairStartBody(new byte[32], adA), null, CancellationToken.None);
        var reply = await AsyncAssert.CompletesAsync(connection.ReceiveAsync(CancellationToken.None).AsTask());

        reply!.Type.Should().Be(MessageTypes.Error);
        MessageSerializer.Unwrap<ErrorBody>(reply).Code.Should().Be(ErrorCodes.BadMessage, "an all-zero ya is the neutral element (G16)");
        await AsyncAssert.CompletesAsync(connection.Completion);
        (await server.WaitForWindowAsync(w => w is PairingWindowState.WrongTry)).Should().Be(new PairingWindowState.WrongTry(code, "127.0.0.1", 4));
    }

    [Fact]
    public async Task PairAsync_ClientClaimsIdOfAnotherPairedPeer_RefusedAndThatPeerKept()
    {
        await using var server = await TestDevice.StartAsync("HQ", _time);
        await using var client = await TestDevice.StartAsync("Branch-02", _time);
        await using var original = await TestIdentity.CreateAsync();
        var paired = client.AsPeer() with { Fingerprint = original.Identity.Fingerprint };
        await server.Devices.UpsertPeerAsync(paired, CancellationToken.None);
        server.Pins.Pin(original.Identity.Fingerprint, client.Identity.Id);
        var code = await server.Pairing.OpenWindowAsync(CancellationToken.None);

        var outcome = await client.PairWithAsync(server, code.Digits);

        outcome.Should().BeOfType<PairingOutcome.Failed>().Which.Failure.Should().Be(PairingFailure.IdentityMismatch);
        server.Devices.Peers.Should().ContainSingle().Which.Should().Be(paired, "a self-declared id never takes over another peer's row");
        server.Pins.Classify(original.Identity.Fingerprint).Should().Be(new CertificateVerdict.Pinned(client.Identity.Id));
        server.Pins.Classify(client.Identity.Fingerprint).Should().NotBeOfType<CertificateVerdict.Pinned>();
        client.Devices.Peers.Should().BeEmpty();
    }

    [Fact]
    public async Task PairAsync_ServerClaimsIdOfAnotherPairedPeer_ClientRefusesAndKeepsThatPeer()
    {
        await using var server = await TestDevice.StartAsync("HQ", _time);
        await using var client = await TestDevice.StartAsync("Branch-02", _time);
        await using var original = await TestIdentity.CreateAsync();
        var paired = server.AsPeer() with { Fingerprint = original.Identity.Fingerprint };
        await client.Devices.UpsertPeerAsync(paired, CancellationToken.None);
        client.Pins.Pin(original.Identity.Fingerprint, server.Identity.Id);
        var code = await server.Pairing.OpenWindowAsync(CancellationToken.None);

        var outcome = await client.PairWithAsync(server, code.Digits);

        outcome.Should().BeOfType<PairingOutcome.Failed>().Which.Failure.Should().Be(PairingFailure.IdentityMismatch);
        client.Devices.Peers.Should().ContainSingle().Which.Should().Be(paired);
        client.Pins.Classify(server.Identity.Fingerprint).Should().BeOfType<CertificateVerdict.Unknown>("no pending pin is left behind");
        server.Devices.Peers.Should().BeEmpty();
    }

    [Fact]
    public async Task PairAsync_ServerFailsAfterStoringThePeer_UndoesItAndKeepsTheCode()
    {
        await using var server = await TestDevice.StartAsync("HQ", _time);
        await using var client = await TestDevice.StartAsync("Branch-02", _time);
        var code = await server.Pairing.OpenWindowAsync(CancellationToken.None);

        // A revoke landing between the store and the pin: Pin throws, as any failure before PairResult would.
        server.Devices.PeerUpserted += (_, peer) =>
        {
            server.Pins.Pin(peer.Fingerprint, peer.Id);
            server.Pins.Unpin(peer.Fingerprint, deny: true);
        };

        var outcome = await client.PairWithAsync(server, code.Digits);
        var state = await server.WaitForWindowAsync(w => w is PairingWindowState.Waiting);

        outcome.Should().BeOfType<PairingOutcome.Failed>();
        server.Devices.Peers.Should().BeEmpty("a pairing the client never got is not kept");
        state.Should().Be(new PairingWindowState.Waiting(code));
        client.Devices.Peers.Should().BeEmpty();
        client.Pins.Classify(server.Identity.Fingerprint).Should().NotBeOfType<CertificateVerdict.Pinned>();
    }

    [Fact]
    public async Task PairAsync_StopPairingWhileTheServerCommits_StillShowsPaired()
    {
        await using var server = await TestDevice.StartAsync("HQ", _time);
        await using var client = await TestDevice.StartAsync("Branch-02", _time);
        var code = await server.Pairing.OpenWindowAsync(CancellationToken.None);
        server.Devices.PeerUpserted += (_, _) => server.Pairing.CloseWindowAsync(CancellationToken.None).GetAwaiter().GetResult();

        var outcome = await client.PairWithAsync(server, code.Digits);
        var state = await server.WaitForWindowAsync(w => w is PairingWindowState.Paired);

        outcome.Should().BeOfType<PairingOutcome.Succeeded>();
        state.Should().BeOfType<PairingWindowState.Paired>().Which.Peer.Peer.Id.Should().Be(client.Identity.Id);
        server.Pins.Classify(client.Identity.Fingerprint).Should().Be(new CertificateVerdict.Pinned(client.Identity.Id));
    }

    [Fact]
    public async Task PairAsync_StopPressedAfterPairResult_ReportsTheCompletedPairing()
    {
        await using var server = await TestDevice.StartAsync("HQ", _time);
        await using var client = await TestDevice.StartAsync("Branch-02", _time);
        var code = await server.Pairing.OpenWindowAsync(CancellationToken.None);
        using var stop = new CancellationTokenSource();
        client.Devices.PeerUpserted += (_, _) => stop.Cancel();

        var outcome = await AsyncAssert.CompletesAsync(client.Pairing.PairAsync(server.Address, code.Digits, stop.Token));

        outcome.Should().BeOfType<PairingOutcome.Succeeded>("the server has already stored and pinned this device");
        client.Pins.Classify(server.Identity.Fingerprint).Should().Be(new CertificateVerdict.Pinned(server.Identity.Id));
        client.Activity.Entries.Should().ContainSingle(e => e.Kind == ActivityKind.Paired);
    }

    private static string WrongCode(PairingCode code) =>
        code.Digits[..7] + (char)('0' + ((code.Digits[7] - '0' + 1) % 10));

    private sealed class CountingConnector : ISocketConnector
    {
        private int _calls;

        public int Calls => _calls;

        public Task<Socket> ConnectAsync(IPEndPoint remote, IPAddress? bindAddress, CancellationToken ct)
        {
            Interlocked.Increment(ref _calls);
            return Task.FromException<Socket>(new SocketException((int)SocketError.ConnectionRefused));
        }
    }
}

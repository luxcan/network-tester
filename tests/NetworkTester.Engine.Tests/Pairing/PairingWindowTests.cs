using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NetworkTester.Domain;
using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Pairing;
using NetworkTester.Engine.Security;
using NetworkTester.Engine.Tests.Support.Fakes;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Pairing;

public sealed class PairingWindowTests
{
    private readonly FakeTimeProvider _time = TestTimes.NewFakeTime();
    private readonly PairingWindow _window;

    public PairingWindowTests() =>
        _window = new PairingWindow(new PinnedCertificateValidator(new FakeDeviceStore(), _time, NullLogger<PinnedCertificateValidator>.Instance), _time);

    [Fact]
    public void TryBegin_WindowClosedFromAChangedHandler_StillReturnsItsOwnTicket()
    {
        _window.Open("hq.example.lan", NetworkTesterDefaults.ControlPort);
        _window.Changed += (_, _) =>
        {
            if (_window.State is PairingWindowState.Contact)
            {
                _window.Close();
            }
        };

        var ticket = _window.TryBegin("10.20.0.5", "Branch-02", out var refusal);

        ticket.Should().NotBeNull("the ticket created under the lock is returned, not the field a Close has since cleared");
        refusal.Should().BeEmpty();
    }

    [Fact]
    public void Succeed_CommittedThenStopPairing_ShowsPaired()
    {
        _window.Open("hq.example.lan", NetworkTesterDefaults.ControlPort);
        var ticket = _window.TryBegin("10.20.0.5", "Branch-02", out _)!;
        _window.TryCommit(ticket).Should().BeTrue();

        _window.Close();
        _window.Succeed(ticket, NewPeer());

        _window.State.Should().BeOfType<PairingWindowState.Paired>("a stored and pinned pairing is never hidden by Stop pairing");
    }

    [Fact]
    public void Succeed_CommittedThenExpired_ShowsPaired()
    {
        _window.Open("hq.example.lan", NetworkTesterDefaults.ControlPort);
        var ticket = _window.TryBegin("10.20.0.5", "Branch-02", out _)!;
        _window.TryCommit(ticket).Should().BeTrue();

        _time.Advance(NetworkTesterDefaults.PairingCodeLifetime);
        _window.State.Should().BeOfType<PairingWindowState.Expired>();
        _window.Succeed(ticket, NewPeer());

        _window.State.Should().BeOfType<PairingWindowState.Paired>();
    }

    [Fact]
    public void Succeed_CommittedThenNewCode_KeepsTheNewCodeOnScreen()
    {
        _window.Open("hq.example.lan", NetworkTesterDefaults.ControlPort);
        var ticket = _window.TryBegin("10.20.0.5", "Branch-02", out _)!;
        _window.TryCommit(ticket).Should().BeTrue();

        var fresh = _window.Open("hq.example.lan", NetworkTesterDefaults.ControlPort);
        _window.Succeed(ticket, NewPeer());

        _window.State.Should().Be(new PairingWindowState.Waiting(fresh));
    }

    [Fact]
    public void Fail_CommitRolledBack_CodeStillOpen()
    {
        var code = _window.Open("hq.example.lan", NetworkTesterDefaults.ControlPort);
        var ticket = _window.TryBegin("10.20.0.5", "Branch-02", out _)!;
        _window.TryCommit(ticket).Should().BeTrue();

        _window.Fail(ticket);

        _window.State.Should().Be(new PairingWindowState.Waiting(code), "an uncounted failure leaves the code usable");
        _window.TryBegin("10.20.0.5", "Branch-02", out _).Should().NotBeNull();
    }

    [Fact]
    public void TryCommit_AfterStopPairing_IsRefused()
    {
        _window.Open("hq.example.lan", NetworkTesterDefaults.ControlPort);
        var ticket = _window.TryBegin("10.20.0.5", "Branch-02", out _)!;

        _window.Close();

        _window.TryCommit(ticket).Should().BeFalse();
        _window.State.Should().BeOfType<PairingWindowState.Off>();
    }

    private PairedPeer NewPeer() => new(NewPeerDevice(), ViaNat: false);

    private PeerDevice NewPeerDevice() => new(
        DeviceId.New(),
        "Branch-02",
        "branch02.example.lan",
        "branch02.example.lan",
        "10.20.0.5",
        new Fingerprint([.. Enumerable.Range(1, Fingerprint.Length).Select(i => (byte)i)]),
        "1.0.0",
        1,
        _time.GetUtcNow(),
        "a.lee",
        DialDirections.Both,
        false,
        null,
        null,
        null);
}

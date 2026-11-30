using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NetworkTester.Domain.Devices;
using NetworkTester.Engine.Security;
using NetworkTester.Engine.Tests.Support.Fakes;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Engine.Tests.Security;

public sealed class PinnedCertificateValidatorTests
{
    private static readonly Fingerprint s_known = new(Enumerable.Repeat((byte)1, 32).ToArray());
    private static readonly Fingerprint s_stranger = new(Enumerable.Repeat((byte)2, 32).ToArray());
    private static readonly DeviceId s_peer = DeviceId.New();

    private readonly FakeTimeProvider _time = TestTimes.NewFakeTime();
    private readonly FakeDeviceStore _devices = new();

    [Fact]
    public void PinnedCertificateValidator_PinnedFingerprint_ClassifiesPinned()
    {
        var pins = NewValidator();
        pins.Pin(s_known, s_peer);

        pins.Classify(s_known).Should().Be(new CertificateVerdict.Pinned(s_peer));
        pins.IsExpected(s_known, s_peer).Should().BeTrue();
        pins.IsExpected(s_known, DeviceId.New()).Should().BeFalse();
    }

    [Fact]
    public void PinnedCertificateValidator_UnknownOutsideWindow_ClassifiesUnknown()
    {
        NewValidator().Classify(s_stranger).Should().BeOfType<CertificateVerdict.Unknown>();
    }

    [Fact]
    public void PinnedCertificateValidator_UnknownInsideWindow_ClassifiesPairOnly()
    {
        var pins = NewValidator();
        pins.PairingWindowOpen = true;

        pins.Classify(s_stranger).Should().BeOfType<CertificateVerdict.PairOnly>();
    }

    [Fact]
    public void PinnedCertificateValidator_DeniedInsideWindow_ClassifiesDenied()
    {
        var pins = NewValidator();
        pins.Pin(s_known, s_peer);
        pins.Unpin(s_known, deny: true);
        pins.PairingWindowOpen = true;

        pins.Classify(s_known).Should().BeOfType<CertificateVerdict.Denied>();
        pins.IsExpected(s_known, s_peer).Should().BeFalse();
    }

    [Fact]
    public void PinnedCertificateValidator_PendingExpired_ClassifiesUnknown()
    {
        var pins = NewValidator();
        pins.AddPending(s_stranger, s_peer, TimeSpan.FromSeconds(30));
        pins.Classify(s_stranger).Should().Be(new CertificateVerdict.Pending(s_peer));
        pins.IsExpected(s_stranger, s_peer).Should().BeTrue();

        _time.Advance(TimeSpan.FromSeconds(31));

        pins.Classify(s_stranger).Should().BeOfType<CertificateVerdict.Unknown>();
    }

    [Fact]
    public async Task PinnedCertificateValidator_Reload_PinsPeersAndDeniesRevoked()
    {
        var revoked = DeviceId.New();
        await _devices.UpsertPeerAsync(Peer(s_peer, s_known), CancellationToken.None);
        await _devices.UpsertPeerAsync(Peer(revoked, s_stranger) with { RevokedUtc = TestTimes.Start }, CancellationToken.None);
        var pins = NewValidator();

        await pins.ReloadAsync(CancellationToken.None);

        pins.Classify(s_known).Should().Be(new CertificateVerdict.Pinned(s_peer));
        pins.Classify(s_stranger).Should().BeOfType<CertificateVerdict.Denied>();
    }

    private static PeerDevice Peer(DeviceId id, Fingerprint fingerprint) => new(
        id, "Branch-02", "branch02.example.lan", "branch02.example.lan", null, fingerprint, "1.0.0", 1, TestTimes.Start, "a.lee",
        DialDirections.Both, false, null, null, null);

    private PinnedCertificateValidator NewValidator() => new(_devices, _time, NullLogger<PinnedCertificateValidator>.Instance);
}

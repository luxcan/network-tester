using System.Runtime.CompilerServices;
using NetworkTester.Domain.Samples;
using NetworkTester.Domain.Specs;

namespace NetworkTester.Domain.Tests.Samples;

public class EchoSampleTests
{
    private static EchoSample Received(long send, long? receive, long? turnaround, EchoStatus status = EchoStatus.Received) =>
        new(7, SizeClass.Small, 72, send, receive, turnaround, responderReceiveNs: 5_000, status, isWarmup: false, loadDirection: null);

    [Fact]
    public void Default_HasNoReceiveTime()
    {
        var sample = default(EchoSample);

        sample.ReceiveNs.Should().BeNull();
        sample.TurnaroundNs.Should().BeNull();
        sample.ResponderReceiveNs.Should().BeNull();
        sample.LoadDirection.Should().BeNull();
        sample.RawRttNs.Should().BeNull();
        sample.NetworkRttNs.Should().BeNull();
    }

    [Fact]
    public void RoundTrip_ZeroReceiveNs_IsNotNull()
    {
        var sample = Received(0, 0, 0);

        sample.ReceiveNs.Should().Be(0);
        sample.TurnaroundNs.Should().Be(0);
        sample.RawRttNs.Should().Be(0);
    }

    [Fact]
    public void NetworkRtt_IsRawMinusTurnaround()
    {
        var sample = Received(1_000, 21_000, 500);

        sample.RawRttNs.Should().Be(20_000);
        sample.NetworkRttNs.Should().Be(19_500);
        Received(1_000, 21_000, 500, EchoStatus.Late).NetworkRttNs.Should().Be(19_500);
        Received(1_000, 21_000, null).NetworkRttNs.Should().BeNull();
        Received(1_000, null, null, EchoStatus.Lost).RawRttNs.Should().BeNull();
    }

    [Fact]
    public void Fields_RoundTrip()
    {
        var sample = new EchoSample(
            uint.MaxValue, SizeClass.Large, 1300, 42, 4_242, 12, 99, EchoStatus.InFlightAtStop, isWarmup: true, TestDirection.ResponderToInitiator);

        sample.Seq.Should().Be(uint.MaxValue);
        sample.SizeClass.Should().Be(SizeClass.Large);
        sample.PayloadBytes.Should().Be(1300);
        sample.SendNs.Should().Be(42);
        sample.ReceiveNs.Should().Be(4_242);
        sample.TurnaroundNs.Should().Be(12);
        sample.ResponderReceiveNs.Should().Be(99);
        sample.Status.Should().Be(EchoStatus.InFlightAtStop);
        sample.IsWarmup.Should().BeTrue();
        sample.LoadDirection.Should().Be(TestDirection.ResponderToInitiator);
    }

    [Fact]
    public void Constructor_NegativeNanoseconds_Throws()
    {
        var create = () => Received(0, -1, 0);

        create.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Size_IsAtMost48Bytes()
    {
        Unsafe.SizeOf<EchoSample>().Should().BeLessThanOrEqualTo(48, "a 24 h run holds 4.32 M of them (G9)");
    }
}

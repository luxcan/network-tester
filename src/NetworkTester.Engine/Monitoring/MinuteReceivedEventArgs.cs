using NetworkTester.Domain.Devices;
using NetworkTester.Domain.Latency;

namespace NetworkTester.Engine.Monitoring;

/// <summary>A minute the pair's initiator shared was stored here (PRP 14 §8 Q1).</summary>
internal sealed class MinuteReceivedEventArgs(DeviceId peer, MinuteRollup rollup, int ratePps) : EventArgs
{
    public DeviceId Peer { get; } = peer;

    public MinuteRollup Rollup { get; } = rollup;

    public int RatePps { get; } = ratePps;
}

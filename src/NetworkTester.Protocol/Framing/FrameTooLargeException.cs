namespace NetworkTester.Protocol.Framing;

/// <summary>A frame length of 0 or above <see cref="FrameCodec.MaxFrameBytes"/> (protocol.md P-3): close, never answer.</summary>
public sealed class FrameTooLargeException(int length)
    : IOException($"Frame length {length} is outside 1..{FrameCodec.MaxFrameBytes}.")
{
    public int Length { get; } = length;
}

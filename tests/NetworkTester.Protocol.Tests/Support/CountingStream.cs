namespace NetworkTester.Protocol.Tests.Support;

/// <summary>A memory stream that counts write calls of every overload; each override writes through the base array overload (which calls no other overload), so one call counts once (PRP 06 G9).</summary>
internal sealed class CountingStream : MemoryStream
{
    public int Writes { get; private set; }

    public override void Write(byte[] buffer, int offset, int count)
    {
        Writes++;
        base.Write(buffer, offset, count);
    }

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        Writes++;
        var copy = buffer.ToArray();
        base.Write(copy, 0, copy.Length);
    }

    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        Writes++;
        base.Write(buffer, offset, count);
        return Task.CompletedTask;
    }

    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        Writes++;
        var copy = buffer.ToArray();
        base.Write(copy, 0, copy.Length);
        return ValueTask.CompletedTask;
    }
}

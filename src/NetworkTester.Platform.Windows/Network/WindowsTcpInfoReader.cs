using System.Buffers.Binary;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using NetworkTester.Domain.Samples;
using NetworkTester.Engine.Platform;
using NetworkTester.Platform.Windows.Interop;

namespace NetworkTester.Platform.Windows.Network;

/// <summary>
/// <c>SIO_TCP_INFO</c> (<c>_WSAIORW(IOC_VENDOR, 39)</c>) with version 1 and <c>SIO_IDEAL_SEND_BACKLOG_QUERY</c>
/// (<c>_IOR('t', 123, ULONG)</c>) through <see cref="Socket.IOControl(int, byte[], byte[])"/>: two small arrays per read,
/// called once a second per stream (PRP 10). Older builds and some loopback fast-path sockets answer
/// <c>WSAEOPNOTSUPP</c>/<c>WSAEINVAL</c>: that is a false, never an exception (G10).
/// </summary>
internal sealed class WindowsTcpInfoReader : ITcpInfoReader
{
    internal const int SioTcpInfo = unchecked((int)0xD8000027);
    internal const int SioIdealSendBacklogQuery = 0x4004747B;
    private const uint Version1 = 1;

    private static readonly int s_infoBytes = Marshal.SizeOf<TcpInfoV1>();

    public bool TryRead(Socket socket, out StreamTcpStats stats)
    {
        ArgumentNullException.ThrowIfNull(socket);
        stats = new StreamTcpStats(0, 0, 0, 0, 0, string.Empty);
        var input = new byte[sizeof(uint)];
        BinaryPrimitives.WriteUInt32LittleEndian(input, Version1);
        var output = new byte[s_infoBytes];
        int returned;
        try
        {
            returned = socket.IOControl(SioTcpInfo, input, output);
        }
        catch (Exception ex) when (ex is SocketException or ObjectDisposedException)
        {
            return false;
        }

        if (returned < s_infoBytes)
        {
            return false;
        }

        var info = MemoryMarshal.Read<TcpInfoV1>(output);
        stats = new StreamTcpStats(
            0,
            info.RttUs,
            info.BytesRetrans,
            (long)Math.Min(info.BytesOut, long.MaxValue),
            info.Cwnd,
            string.Empty);
        return true;
    }

    public int? IdealSendBacklog(Socket socket)
    {
        ArgumentNullException.ThrowIfNull(socket);
        var output = new byte[sizeof(uint)];
        try
        {
            return socket.IOControl(SioIdealSendBacklogQuery, null, output) == sizeof(uint)
                ? (int)Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(output), int.MaxValue)
                : null;
        }
        catch (Exception ex) when (ex is SocketException or ObjectDisposedException)
        {
            return null;
        }
    }
}

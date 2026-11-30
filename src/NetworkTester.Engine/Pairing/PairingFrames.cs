using System.Text;
using NetworkTester.Domain;
using NetworkTester.Domain.Devices;
using NetworkTester.Protocol.Messages.Pairing;

namespace NetworkTester.Engine.Pairing;

/// <summary>
/// The P-7 inputs both sides (and the golden transcript) build identically: CI, sid, AD with P-7's 1-byte
/// <c>lv</c>, the ASCII PRS and the <c>PairIdentity</c> body.
/// </summary>
internal static class PairingFrames
{
    private const int GuidBytes = 16;

    public static ReadOnlySpan<byte> ChannelPrefix => "NetworkTester-pair-v1"u8;

    /// <summary>CI = "NetworkTester-pair-v1" ‖ lv(fpInit) ‖ lv(fpResp), as THIS side observed both certificates.</summary>
    public static byte[] ChannelIdentifier(Fingerprint initiator, Fingerprint responder) =>
        [.. ChannelPrefix, .. Lv(initiator.Bytes), .. Lv(responder.Bytes)];

    /// <summary>sid = nonceClient ‖ nonceServer (the Hello / HelloAck nonces).</summary>
    public static byte[] Sid(ReadOnlySpan<byte> clientNonce, ReadOnlySpan<byte> serverNonce) => [.. clientNonce, .. serverNonce];

    /// <summary>AD = lv(deviceId, 16 B big-endian) ‖ lv(fingerprint).</summary>
    public static byte[] AssociatedData(DeviceId id, Fingerprint fingerprint)
    {
        Span<byte> guid = stackalloc byte[GuidBytes];
        id.Value.TryWriteBytes(guid, bigEndian: true, out _);
        return [.. Lv(guid), .. Lv(fingerprint.Bytes)];
    }

    /// <summary>PRS = the 8 digits as ASCII; the caller zeroes it.</summary>
    public static byte[] Prs(string digits)
    {
        if (digits.Length != NetworkTesterDefaults.PairingCodeDigits || !digits.All(char.IsAsciiDigit))
        {
            throw new ArgumentException("A pairing code is 8 digits.", nameof(digits));
        }

        return Encoding.ASCII.GetBytes(digits);
    }

    public static PairIdentityBody Identity(LocalDevice local, string hostname, string appVersion, byte[] certificateDer)
    {
        ArgumentNullException.ThrowIfNull(local);
        return new PairIdentityBody(local.Id.Value, local.Name, hostname, appVersion, local.AdvertisedAddress, local.ControlPort, local.DataPort, certificateDer);
    }

    private static byte[] Lv(ReadOnlySpan<byte> part) => [checked((byte)part.Length), .. part];
}

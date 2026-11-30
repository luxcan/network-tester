namespace NetworkTester.Protocol.Messages.Pairing;

/// <summary>CPace steps 6 and 7 (protocol.md P-7): each side's identity; <see cref="CertificateDer"/> 1-8,192 B.</summary>
public sealed record PairIdentityBody(
    Guid DeviceId,
    string DeviceName,
    string Hostname,
    string AppVersion,
    string AdvertisedAddress,
    int ControlPort,
    int DataPort,
    byte[] CertificateDer);

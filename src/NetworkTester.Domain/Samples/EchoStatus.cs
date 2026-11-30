namespace NetworkTester.Domain.Samples;

public enum EchoStatus : byte
{
    Received,
    Lost,
    Late,
    InFlightAtStop,
    SendFailedMessageSize,
}

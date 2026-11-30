namespace NetworkTester.Domain.Activity;

public enum ActivityKind
{
    Test,
    AppClosed,
    RefusedConnections,
    LimitsChanged,
    Paired,
    Revoked,
    IdentityChanged,
    AddressChanged,
    SettingsChanged,
    FindMtu,
    SelfTest,
    RemoveFromPc,
}

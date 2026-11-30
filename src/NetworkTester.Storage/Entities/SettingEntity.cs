namespace NetworkTester.Storage.Entities;

/// <summary>A row of <c>Settings</c>: invariant-culture text.</summary>
public sealed class SettingEntity
{
    public string Key { get; set; } = string.Empty;

    public string Value { get; set; } = string.Empty;
}

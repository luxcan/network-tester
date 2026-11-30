namespace NetworkTester.Engine.Persistence;

/// <summary>Key/value settings (<see cref="SettingKeys"/>), invariant-culture text.</summary>
public interface ISettingsStore
{
    Task<IReadOnlyDictionary<string, string>> GetAllAsync(CancellationToken ct);

    Task SetAsync(string key, string value, CancellationToken ct);
}

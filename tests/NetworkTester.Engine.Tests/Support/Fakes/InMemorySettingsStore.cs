using NetworkTester.Engine.Persistence;

namespace NetworkTester.Engine.Tests.Support.Fakes;

/// <summary>An in-memory <see cref="ISettingsStore"/>; tests set values with the <see cref="SettingKeys"/> constants.</summary>
internal sealed class InMemorySettingsStore : ISettingsStore
{
    private readonly Lock _lock = new();
    private readonly Dictionary<string, string> _values = new(StringComparer.Ordinal);

    /// <summary>A copy of every stored row (PRP 13: what the self-test wrote).</summary>
    public IReadOnlyDictionary<string, string> Values
    {
        get
        {
            lock (_lock)
            {
                return new Dictionary<string, string>(_values, StringComparer.Ordinal);
            }
        }
    }

    public Task<IReadOnlyDictionary<string, string>> GetAllAsync(CancellationToken ct)
    {
        lock (_lock)
        {
            return Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string>(_values, StringComparer.Ordinal));
        }
    }

    public Task SetAsync(string key, string value, CancellationToken ct)
    {
        Set(key, value);
        return Task.CompletedTask;
    }

    public void Set(string key, string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(value);
        lock (_lock)
        {
            _values[key] = value;
        }
    }
}

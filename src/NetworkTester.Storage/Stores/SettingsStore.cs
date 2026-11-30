using Microsoft.EntityFrameworkCore;
using NetworkTester.Engine.Persistence;
using NetworkTester.Storage.Entities;

namespace NetworkTester.Storage.Stores;

/// <summary>The Settings table (FEATURES 2.8 Config: no appsettings.json, everything lives in the database).</summary>
public sealed class SettingsStore(IDbContextFactory<NetworkTesterDbContext> contexts) : ISettingsStore
{
    public async Task<IReadOnlyDictionary<string, string>> GetAllAsync(CancellationToken ct)
    {
        await using var context = await contexts.CreateDbContextAsync(ct).ConfigureAwait(false);
        return await context.Settings.AsNoTracking()
            .ToDictionaryAsync(s => s.Key, s => s.Value, StringComparer.Ordinal, ct)
            .ConfigureAwait(false);
    }

    public async Task SetAsync(string key, string value, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(value);
        await using var context = await contexts.CreateDbContextAsync(ct).ConfigureAwait(false);
        var row = await context.Settings.FirstOrDefaultAsync(s => s.Key == key, ct).ConfigureAwait(false);
        if (row is null)
        {
            context.Settings.Add(new SettingEntity { Key = key, Value = value });
        }
        else
        {
            row.Value = value;
        }

        await context.SaveChangesAsync(ct).ConfigureAwait(false);
    }
}

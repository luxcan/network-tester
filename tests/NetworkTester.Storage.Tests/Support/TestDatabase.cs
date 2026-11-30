using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using NetworkTester.Engine.Hosting;
using NetworkTester.Storage.Logging;
using NetworkTester.Tests.Shared;

namespace NetworkTester.Storage.Tests.Support;

/// <summary>
/// One initialised database in its own <see cref="SandboxFolder"/>, wired exactly as the app wires Storage
/// (<see cref="StorageServiceCollectionExtensions.AddNetworkTesterStorage"/>). Dispose stops the services, releases
/// THIS database's pool (never ClearAllPools, G10) and deletes the folder.
/// </summary>
internal sealed class TestDatabase : IDisposable
{
    private readonly ServiceProvider _services;

    private TestDatabase(SandboxFolder sandbox, FakeTimeProvider time)
    {
        Sandbox = sandbox;
        Time = time;
        Paths = new AppPaths(sandbox.AppDirectory);
        _services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IAppPaths>(Paths)
            .AddSingleton<TimeProvider>(time)
            .AddNetworkTesterStorage()
            .BuildServiceProvider();
        var connectionString = DatabaseInitializer.ConnectionString(Paths);
        sandbox.RegisterCleanup(_services.Dispose);
        sandbox.RegisterCleanup(() => SqliteConnection.ClearPool(new SqliteConnection(connectionString)));
    }

    public SandboxFolder Sandbox { get; }

    public FakeTimeProvider Time { get; }

    public AppPaths Paths { get; }

    public IServiceProvider Services => _services;

    public IDbContextFactory<NetworkTesterDbContext> Contexts => Get<IDbContextFactory<NetworkTesterDbContext>>();

    /// <summary>A new sandbox; the database is migrated unless <paramref name="initialize"/> is false.</summary>
    public static async Task<TestDatabase> CreateAsync(bool initialize = true)
    {
        var sandbox = new SandboxFolder();
        var database = new TestDatabase(sandbox, TestTimes.NewFakeTime());
        if (initialize)
        {
            await database.Get<DatabaseInitializer>().InitializeAsync(CancellationToken.None);
        }

        return database;
    }

    public T Get<T>()
        where T : notnull => _services.GetRequiredService<T>();

    /// <summary>The logger provider's queue drained into the table: dispose the provider (bounded at 1 s).</summary>
    public async Task FlushLogsAsync() => await Get<DbLoggerProvider>().DisposeAsync();

    public async Task<T> ScalarAsync<T>(string sql)
    {
        await using var context = await Contexts.CreateDbContextAsync();
        await context.Database.OpenConnectionAsync();
        await using var command = context.Database.GetDbConnection().CreateCommand();
        command.CommandText = sql;
        var value = await command.ExecuteScalarAsync();
        return (T)Convert.ChangeType(value!, typeof(T), System.Globalization.CultureInfo.InvariantCulture);
    }

    public async Task<List<string>> TextColumnAsync(string sql)
    {
        await using var context = await Contexts.CreateDbContextAsync();
        await context.Database.OpenConnectionAsync();
        await using var command = context.Database.GetDbConnection().CreateCommand();
        command.CommandText = sql;
        await using var reader = await command.ExecuteReaderAsync();
        var values = new List<string>();
        while (await reader.ReadAsync())
        {
            values.Add(reader.GetString(0));
        }

        return values;
    }

    public void Dispose() => Sandbox.Dispose();
}

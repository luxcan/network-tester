using System.Reflection;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NetworkTester.Storage.Tests.Support;

namespace NetworkTester.Storage.Tests;

public sealed class DatabaseInitializerTests
{
    private static readonly string[] s_tables =
    [
        "Activity", "ClockChecks", "Devices", "Gaps", "LinkSettings", "Logs", "RevokedIdentities", "Rollups", "RunSamples",
        "Runs", "Settings", "TimelineNotes",
    ];

    [Fact]
    public void Migrations_EveryMigration_HasMigrationAttribute()
    {
        var migrations = typeof(NetworkTesterDbContext).Assembly.GetTypes()
            .Where(type => type.IsSubclassOf(typeof(Migration)))
            .ToList();

        migrations.Should().NotBeEmpty();
        foreach (var migration in migrations)
        {
            migration.GetCustomAttribute<MigrationAttribute>().Should().NotBeNull("{0} needs its Designer file (G1)", migration.Name);
            migration.GetCustomAttribute<DbContextAttribute>()!.ContextType.Should().Be<NetworkTesterDbContext>();
        }
    }

    [Fact]
    public async Task DbContext_Model_HasNoPendingModelChanges()
    {
        using var database = await TestDatabase.CreateAsync(initialize: false);
        await using var context = await database.Contexts.CreateDbContextAsync();

        context.Database.HasPendingModelChanges().Should().BeFalse("a model change needs dotnet ef migrations add (G2)");
    }

    [Fact]
    public async Task DatabaseInitializer_FreshFolder_CreatesDbInWalMode()
    {
        using var database = await TestDatabase.CreateAsync();

        File.Exists(database.Paths.DatabasePath).Should().BeTrue();
        (await database.TextColumnAsync("PRAGMA journal_mode;")).Should().Equal("wal");
        var tables = await database.TextColumnAsync("SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%'");
        tables.Should().Contain(s_tables).And.Contain("__EFMigrationsHistory");
        tables.Except(["__EFMigrationsHistory", "__EFMigrationsLock"]).Should().HaveCount(s_tables.Length);
    }

    [Fact]
    public async Task DatabaseInitializer_SecondRun_IsIdempotent()
    {
        using var database = await TestDatabase.CreateAsync();

        await database.Get<DatabaseInitializer>().InitializeAsync(CancellationToken.None);

        await using var context = await database.Contexts.CreateDbContextAsync();
        var declared = context.Database.GetMigrations().Count();
        (await database.ScalarAsync<long>("SELECT COUNT(*) FROM \"__EFMigrationsHistory\"")).Should().Be(declared, "each migration is applied once, however often the initializer runs");
    }

    [Fact]
    public async Task DatabaseInitializer_CorruptFile_ThrowsSqliteException()
    {
        using var database = await TestDatabase.CreateAsync(initialize: false);
        database.Paths.EnsureDataDirectory();
        await File.WriteAllBytesAsync(database.Paths.DatabasePath, [.. Enumerable.Repeat((byte)0x5A, 4096)]);

        var act = () => database.Get<DatabaseInitializer>().InitializeAsync(CancellationToken.None);

        await act.Should().ThrowAsync<SqliteException>();
    }

    [Fact]
    public async Task SqlitePragmaInterceptor_PooledConnection_HasSynchronousNormalAndTempStoreMemory()
    {
        using var database = await TestDatabase.CreateAsync();

        (await database.ScalarAsync<long>("PRAGMA synchronous;")).Should().Be(1);
        (await database.ScalarAsync<long>("PRAGMA temp_store;")).Should().Be(2);
    }
}

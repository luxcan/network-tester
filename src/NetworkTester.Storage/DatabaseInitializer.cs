using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NetworkTester.Engine.Hosting;

namespace NetworkTester.Storage;

/// <summary>
/// Creates <c>data\</c>, migrates the database and turns WAL on (persistent in the file). Throws
/// <see cref="SqliteException"/>, <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/> when the
/// database cannot be opened; PRP 15 catches that and writes <c>startup-error.txt</c>.
/// </summary>
public sealed class DatabaseInitializer(IAppPaths paths)
{
    private const int DefaultTimeoutSeconds = 30;

    public async Task InitializeAsync(CancellationToken ct)
    {
        paths.EnsureDataDirectory();
        var context = new NetworkTesterDbContext(CreateOptions(paths));
        await using (context.ConfigureAwait(false))
        {
            await context.Database.MigrateAsync(ct).ConfigureAwait(false);
            await context.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;", ct).ConfigureAwait(false);
        }
    }

    /// <summary>The one connection string for the database: pooled, created when missing, 30 s busy timeout.</summary>
    public static string ConnectionString(IAppPaths paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        return new SqliteConnectionStringBuilder
        {
            DataSource = paths.DatabasePath,
            Pooling = true,
            Mode = SqliteOpenMode.ReadWriteCreate,
            DefaultTimeout = DefaultTimeoutSeconds,
        }.ToString();
    }

    /// <summary>SQLite at <see cref="ConnectionString"/> with the per-connection pragmas (G3, G4).</summary>
    internal static void Configure(DbContextOptionsBuilder builder, IAppPaths paths) =>
        builder.UseSqlite(ConnectionString(paths)).AddInterceptors(SqlitePragmaInterceptor.Instance);

    internal static DbContextOptions<NetworkTesterDbContext> CreateOptions(IAppPaths paths)
    {
        var builder = new DbContextOptionsBuilder<NetworkTesterDbContext>();
        Configure(builder, paths);
        return builder.Options;
    }
}

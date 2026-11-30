using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace NetworkTester.Storage;

/// <summary>
/// For <c>dotnet ef</c> only. The database is the path given after <c>--</c>, else in memory: never a fixed path and
/// never %TEMP% (PRP 05).
/// </summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<NetworkTesterDbContext>
{
    private const string InMemory = ":memory:";

    public NetworkTesterDbContext CreateDbContext(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        var dataSource = args.Length > 0 && !string.IsNullOrWhiteSpace(args[0]) ? args[0] : InMemory;
        var connectionString = new SqliteConnectionStringBuilder { DataSource = dataSource }.ToString();
        var options = new DbContextOptionsBuilder<NetworkTesterDbContext>().UseSqlite(connectionString).Options;
        return new NetworkTesterDbContext(options);
    }
}

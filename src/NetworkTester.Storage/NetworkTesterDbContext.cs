using Microsoft.EntityFrameworkCore;
using NetworkTester.Storage.Entities;

namespace NetworkTester.Storage;

/// <summary>The ONE database, <c>data\networktester.db</c> (contracts.md § 6). Short-lived: one context per store call.</summary>
public sealed class NetworkTesterDbContext(DbContextOptions<NetworkTesterDbContext> options) : DbContext(options)
{
    public DbSet<DeviceEntity> Devices => Set<DeviceEntity>();

    public DbSet<RevokedIdentityEntity> RevokedIdentities => Set<RevokedIdentityEntity>();

    public DbSet<LinkSettingsEntity> LinkSettings => Set<LinkSettingsEntity>();

    public DbSet<RunEntity> Runs => Set<RunEntity>();

    public DbSet<RunSampleEntity> RunSamples => Set<RunSampleEntity>();

    public DbSet<RollupEntity> Rollups => Set<RollupEntity>();

    public DbSet<GapEntity> Gaps => Set<GapEntity>();

    public DbSet<TimelineNoteEntity> TimelineNotes => Set<TimelineNoteEntity>();

    public DbSet<ActivityEntity> Activity => Set<ActivityEntity>();

    public DbSet<ClockCheckEntity> ClockChecks => Set<ClockCheckEntity>();

    public DbSet<SettingEntity> Settings => Set<SettingEntity>();

    public DbSet<LogEntity> Logs => Set<LogEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(NetworkTesterDbContext).Assembly);
}

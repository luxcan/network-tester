using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace NetworkTester.Storage.Entities;

internal sealed class RollupEntityConfiguration : IEntityTypeConfiguration<RollupEntity>
{
    public void Configure(EntityTypeBuilder<RollupEntity> builder)
    {
        builder.ToTable("Rollups");
        builder.HasKey(r => new { r.PeerId, r.MinuteUtcTicks });
        builder.Property(r => r.Resolution).HasConversion<string>();
    }
}

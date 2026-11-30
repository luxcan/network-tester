using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace NetworkTester.Storage.Entities;

internal sealed class GapEntityConfiguration : IEntityTypeConfiguration<GapEntity>
{
    public void Configure(EntityTypeBuilder<GapEntity> builder)
    {
        builder.ToTable("Gaps");
        builder.HasKey(g => g.Id);
        builder.Property(g => g.Kind).HasConversion<string>();
        builder.HasIndex(g => new { g.PeerId, g.StartUtcTicks });
    }
}

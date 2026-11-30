using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace NetworkTester.Storage.Entities;

internal sealed class LinkSettingsEntityConfiguration : IEntityTypeConfiguration<LinkSettingsEntity>
{
    public void Configure(EntityTypeBuilder<LinkSettingsEntity> builder)
    {
        builder.ToTable("LinkSettings");
        builder.HasKey(l => l.PeerId);
        builder.Property(l => l.PeerId).ValueGeneratedNever();
        builder.Property(l => l.LastLightProfile).HasConversion<string>();
    }
}

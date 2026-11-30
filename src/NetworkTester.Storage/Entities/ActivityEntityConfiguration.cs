using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace NetworkTester.Storage.Entities;

internal sealed class ActivityEntityConfiguration : IEntityTypeConfiguration<ActivityEntity>
{
    public void Configure(EntityTypeBuilder<ActivityEntity> builder)
    {
        builder.ToTable("Activity");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Kind).HasConversion<string>();
        builder.Property(a => a.OutcomeTone).HasConversion<string>();
        builder.HasIndex(a => a.UtcTicks);
        builder.HasIndex(a => new { a.PeerId, a.UtcTicks });
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace NetworkTester.Storage.Entities;

internal sealed class ClockCheckEntityConfiguration : IEntityTypeConfiguration<ClockCheckEntity>
{
    public void Configure(EntityTypeBuilder<ClockCheckEntity> builder)
    {
        builder.ToTable("ClockChecks");
        builder.HasKey(c => c.Id);
        builder.HasIndex(c => c.AtUtcTicks);
    }
}

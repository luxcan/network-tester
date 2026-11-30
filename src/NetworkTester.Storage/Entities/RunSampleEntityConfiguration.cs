using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace NetworkTester.Storage.Entities;

internal sealed class RunSampleEntityConfiguration : IEntityTypeConfiguration<RunSampleEntity>
{
    public void Configure(EntityTypeBuilder<RunSampleEntity> builder)
    {
        builder.ToTable("RunSamples");
        builder.HasKey(s => new { s.RunId, s.Kind, s.ChunkIndex });
        builder.Property(s => s.Kind).HasConversion<string>();
        builder.HasIndex(s => s.EndUtcTicks);
    }
}

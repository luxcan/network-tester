using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NetworkTester.Engine.Persistence;

namespace NetworkTester.Storage.Entities;

internal sealed class TimelineNoteEntityConfiguration : IEntityTypeConfiguration<TimelineNoteEntity>
{
    public void Configure(EntityTypeBuilder<TimelineNoteEntity> builder)
    {
        builder.ToTable("TimelineNotes");
        builder.HasKey(n => n.Id);
        builder.Property(n => n.Text).HasMaxLength(TimelineNote.MaxTextLength);
        builder.HasIndex(n => new { n.PeerId, n.AtUtcTicks });
    }
}

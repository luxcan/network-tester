using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace NetworkTester.Storage.Entities;

internal sealed class RevokedIdentityEntityConfiguration : IEntityTypeConfiguration<RevokedIdentityEntity>
{
    public void Configure(EntityTypeBuilder<RevokedIdentityEntity> builder)
    {
        builder.ToTable("RevokedIdentities");
        builder.HasKey(r => r.FingerprintHex);
    }
}

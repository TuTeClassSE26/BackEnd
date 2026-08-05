using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Infrastructure.Persistence.Configurations.Users;

public class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> builder)
    {
        builder.ToTable("RefreshTokens");

        builder.HasKey(r => r.RefreshTokenId);

        builder.Property(r => r.TokenHash).HasMaxLength(512).IsRequired();
        builder.Property(r => r.CreatedByIp).HasMaxLength(64);
        builder.Property(r => r.RevokedByIp).HasMaxLength(64);
        builder.Property(r => r.ReplacedByTokenHash).HasMaxLength(512);

        builder.HasIndex(r => r.TokenHash)
            .IsUnique()
            .HasDatabaseName("UX_RefreshTokens_TokenHash")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasIndex(r => new { r.UserId, r.ExpiresAt })
            .HasDatabaseName("IX_RefreshTokens_UserId_ExpiresAt")
            .HasFilter("\"IsDeleted\" = false AND \"RevokedAt\" IS NULL");
    }
}

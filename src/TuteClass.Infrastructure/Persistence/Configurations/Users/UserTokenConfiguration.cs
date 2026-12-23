using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Infrastructure.Persistence.Configurations.Users;

public sealed class UserTokenConfiguration : IEntityTypeConfiguration<UserToken>
{
    public void Configure(EntityTypeBuilder<UserToken> builder)
    {
        builder.ToTable("UserTokens");

        builder.HasKey(t => t.UserTokenId);

        builder.Property(t => t.TokenType).HasMaxLength(80).IsRequired();
        builder.Property(t => t.TokenHash).HasMaxLength(256).IsRequired();

        builder.ToTable(t =>
        {
            t.HasCheckConstraint(
                "CK_UserTokens_TokenType",
                "\"TokenType\" IN ('EmailVerification', 'PasswordReset')");
        });

        builder.HasIndex(t => t.TokenHash)
            .IsUnique()
            .HasDatabaseName("UX_UserTokens_TokenHash")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasIndex(t => new { t.UserId, t.TokenType })
            .HasDatabaseName("IX_UserTokens_UserId_TokenType")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasIndex(t => new { t.TokenType, t.ExpiresAt })
            .HasDatabaseName("IX_UserTokens_TokenType_ExpiresAt")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasOne(t => t.User)
            .WithMany(u => u.UserTokens)
            .HasForeignKey(t => t.UserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Classes;

namespace TuteClass.Infrastructure.Persistence.Configurations.Classes;

public class ClassInvitationConfiguration : IEntityTypeConfiguration<ClassInvitation>
{
    public void Configure(EntityTypeBuilder<ClassInvitation> builder)
    {
        builder.ToTable("ClassInvitations");

        builder.HasKey(i => i.InvitationId);

        builder.Property(i => i.InviteCode).HasMaxLength(20).IsRequired();
        builder.Property(i => i.InviteToken).HasMaxLength(128).IsRequired();

        builder.HasIndex(i => i.InviteCode)
            .IsUnique()
            .HasDatabaseName("UX_ClassInvitations_InviteCode")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasIndex(i => i.InviteToken)
            .IsUnique()
            .HasDatabaseName("UX_ClassInvitations_InviteToken")
            .HasFilter("\"IsDeleted\" = false");
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Communication;

namespace TuteClass.Infrastructure.Persistence.Configurations.Communication;

public class ChatUserPreferencesConfiguration : IEntityTypeConfiguration<ChatUserPreferences>
{
    public void Configure(EntityTypeBuilder<ChatUserPreferences> builder)
    {
        builder.ToTable("ChatUserPreferences");

        builder.HasKey(e => e.UserPreferenceId);

        builder.HasIndex(e => e.UserId)
            .IsUnique()
            .HasDatabaseName("UX_ChatUserPreferences_UserId")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasOne(e => e.User)
            .WithMany()
            .HasForeignKey(e => e.UserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

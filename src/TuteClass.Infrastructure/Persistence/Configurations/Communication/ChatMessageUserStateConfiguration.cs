using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Communication;

namespace TuteClass.Infrastructure.Persistence.Configurations.Communication;

public class ChatMessageUserStateConfiguration : IEntityTypeConfiguration<ChatMessageUserState>
{
    public void Configure(EntityTypeBuilder<ChatMessageUserState> builder)
    {
        builder.ToTable("ChatMessageUserStates");

        builder.HasKey(e => e.MessageUserStateId);

        builder.HasIndex(e => new { e.MessageId, e.UserId })
            .IsUnique()
            .HasDatabaseName("UX_ChatMessageUserStates_MessageId_UserId")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasIndex(e => e.UserId)
            .HasDatabaseName("IX_ChatMessageUserStates_UserId");

        builder.HasOne(e => e.Message)
            .WithMany(m => m.UserStates)
            .HasForeignKey(e => e.MessageId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.User)
            .WithMany()
            .HasForeignKey(e => e.UserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

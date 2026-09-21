using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Communication;

namespace TuteClass.Infrastructure.Persistence.Configurations.Communication;

public class ChatReadStateConfiguration : IEntityTypeConfiguration<ChatReadState>
{
    public void Configure(EntityTypeBuilder<ChatReadState> builder)
    {
        builder.ToTable("ChatReadStates");

        builder.HasKey(e => e.ReadStateId);

        builder.HasIndex(e => new { e.ConversationId, e.UserId })
            .IsUnique()
            .HasDatabaseName("UX_ChatReadStates_ConversationId_UserId")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasOne(e => e.Conversation)
            .WithMany(c => c.ReadStates)
            .HasForeignKey(e => e.ConversationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.User)
            .WithMany()
            .HasForeignKey(e => e.UserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Communication;

namespace TuteClass.Infrastructure.Persistence.Configurations.Communication;

public class ChatMessageConfiguration : IEntityTypeConfiguration<ChatMessage>
{
    public void Configure(EntityTypeBuilder<ChatMessage> builder)
    {
        builder.ToTable("ChatMessages");

        builder.HasKey(e => e.MessageId);

        builder.Property(e => e.Text).HasMaxLength(4000);
        builder.Property(e => e.Kind).HasMaxLength(20).IsRequired();
        builder.Property(e => e.ContentParts).HasColumnType("jsonb");

        builder.HasIndex(e => e.ReplyToMessageId)
            .HasDatabaseName("IX_ChatMessages_ReplyToMessageId");

        builder.HasIndex(e => new { e.ConversationId, e.Sequence })
            .IsUnique()
            .HasDatabaseName("UX_ChatMessages_ConversationId_Sequence")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasIndex(e => new { e.ConversationId, e.SenderUserId, e.ClientMessageId })
            .IsUnique()
            .HasDatabaseName("UX_ChatMessages_ConversationId_SenderUserId_ClientMessageId")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasOne(e => e.Conversation)
            .WithMany(c => c.Messages)
            .HasForeignKey(e => e.ConversationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.Sender)
            .WithMany()
            .HasForeignKey(e => e.SenderUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.ReplyToMessage)
            .WithMany()
            .HasForeignKey(e => e.ReplyToMessageId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.RetractedBy)
            .WithMany()
            .HasForeignKey(e => e.RetractedByUserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Communication;
using TuteClass.Domain.Enums;

namespace TuteClass.Infrastructure.Persistence.Configurations.Communication;

public class ChatMessagePinConfiguration : IEntityTypeConfiguration<ChatMessagePin>
{
    public void Configure(EntityTypeBuilder<ChatMessagePin> builder)
    {
        builder.ToTable("ChatMessagePins", table =>
        {
            table.HasCheckConstraint(
                "CK_ChatMessagePins_Slot",
                $"\"Slot\" BETWEEN {ChatPinRules.MinSlot} AND {ChatPinRules.MaxSlot}");
        });

        builder.HasKey(e => e.MessagePinId);

        builder.HasIndex(e => new { e.ConversationId, e.Slot })
            .IsUnique()
            .HasDatabaseName("UX_ChatMessagePins_ConversationId_Slot")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasIndex(e => new { e.ConversationId, e.MessageId })
            .IsUnique()
            .HasDatabaseName("UX_ChatMessagePins_ConversationId_MessageId")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasIndex(e => new { e.ConversationId, e.PinnedAt })
            .HasDatabaseName("IX_ChatMessagePins_ConversationId_PinnedAt")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasOne(e => e.Conversation)
            .WithMany(c => c.Pins)
            .HasForeignKey(e => e.ConversationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.Message)
            .WithMany(m => m.Pins)
            .HasForeignKey(e => e.MessageId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.PinnedBy)
            .WithMany()
            .HasForeignKey(e => e.PinnedByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.UnpinnedBy)
            .WithMany()
            .HasForeignKey(e => e.UnpinnedByUserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

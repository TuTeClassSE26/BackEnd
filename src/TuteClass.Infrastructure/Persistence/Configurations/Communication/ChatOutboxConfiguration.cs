using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Communication;

namespace TuteClass.Infrastructure.Persistence.Configurations.Communication;

public class ChatOutboxConfiguration : IEntityTypeConfiguration<ChatOutbox>
{
    public void Configure(EntityTypeBuilder<ChatOutbox> builder)
    {
        builder.ToTable("ChatOutbox");

        builder.HasKey(e => e.ChatOutboxId);

        builder.Property(e => e.EventType).HasMaxLength(80).IsRequired();
        builder.Property(e => e.OperationKey).HasMaxLength(200).IsRequired();
        builder.Property(e => e.RecipientUserIdsJson).IsRequired();
        builder.Property(e => e.PayloadJson).IsRequired();
        builder.Property(e => e.Status).HasMaxLength(30).IsRequired();
        builder.Property(e => e.ErrorCode).HasMaxLength(80);

        builder.HasIndex(e => e.EventId)
            .IsUnique()
            .HasDatabaseName("UX_ChatOutbox_EventId");

        builder.HasIndex(e => e.OperationKey)
            .IsUnique()
            .HasDatabaseName("UX_ChatOutbox_OperationKey");

        builder.HasIndex(e => new { e.Status, e.NextAttemptAt, e.OccurredAt })
            .HasDatabaseName("IX_ChatOutbox_Claim");

        builder.HasOne(e => e.Conversation)
            .WithMany()
            .HasForeignKey(e => e.ConversationId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Application.Services.Communication.Helpers;
using TuteClass.Domain.Entities.Communication;

namespace TuteClass.Infrastructure.Persistence.Configurations.Communication;

public class ChatMessageLinkConfiguration : IEntityTypeConfiguration<ChatMessageLink>
{
    public void Configure(EntityTypeBuilder<ChatMessageLink> builder)
    {
        builder.ToTable("ChatMessageLinks");

        builder.HasKey(e => e.MessageLinkId);

        builder.Property(e => e.Url).HasMaxLength(ChatHttpLinkExtractor.MaxUrlLength).IsRequired();
        builder.Property(e => e.Host).HasMaxLength(253).IsRequired();
        builder.Property(e => e.Title).HasMaxLength(ChatHttpLinkExtractor.MaxTitleLength).IsRequired();

        builder.HasIndex(e => new { e.MessageId, e.Url })
            .IsUnique()
            .HasDatabaseName("UX_ChatMessageLinks_MessageId_Url")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasIndex(e => new { e.ConversationId, e.MessageId })
            .HasDatabaseName("IX_ChatMessageLinks_ConversationId_MessageId")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasOne(e => e.Conversation)
            .WithMany(c => c.MessageLinks)
            .HasForeignKey(e => e.ConversationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.Message)
            .WithMany(m => m.Links)
            .HasForeignKey(e => e.MessageId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

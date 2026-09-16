using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Communication;

namespace TuteClass.Infrastructure.Persistence.Configurations.Communication;

public class ChatMessageMentionConfiguration : IEntityTypeConfiguration<ChatMessageMention>
{
    public void Configure(EntityTypeBuilder<ChatMessageMention> builder)
    {
        builder.ToTable("ChatMessageMentions");

        builder.HasKey(e => e.MessageMentionId);

        builder.HasIndex(e => new { e.MessageId, e.MentionedUserId })
            .IsUnique()
            .HasDatabaseName("UX_ChatMessageMentions_MessageId_MentionedUserId")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasIndex(e => e.MentionedUserId)
            .HasDatabaseName("IX_ChatMessageMentions_MentionedUserId");

        builder.HasOne(e => e.Message)
            .WithMany(m => m.Mentions)
            .HasForeignKey(e => e.MessageId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.MentionedUser)
            .WithMany()
            .HasForeignKey(e => e.MentionedUserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

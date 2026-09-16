using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Communication;

namespace TuteClass.Infrastructure.Persistence.Configurations.Communication;

public class ChatReactionConfiguration : IEntityTypeConfiguration<ChatReaction>
{
    public void Configure(EntityTypeBuilder<ChatReaction> builder)
    {
        builder.ToTable("ChatReactions");

        builder.HasKey(e => e.ReactionId);

        builder.Property(e => e.EmojiCode).HasMaxLength(16).IsRequired();

        builder.HasIndex(e => new { e.MessageId, e.UserId })
            .IsUnique()
            .HasDatabaseName("UX_ChatReactions_MessageId_UserId")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasOne(e => e.Message)
            .WithMany(m => m.Reactions)
            .HasForeignKey(e => e.MessageId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.User)
            .WithMany()
            .HasForeignKey(e => e.UserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

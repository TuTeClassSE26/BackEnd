using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Communication;

namespace TuteClass.Infrastructure.Persistence.Configurations.Communication;

public class ChatMembershipPeriodConfiguration : IEntityTypeConfiguration<ChatMembershipPeriod>
{
    public void Configure(EntityTypeBuilder<ChatMembershipPeriod> builder)
    {
        builder.ToTable("ChatMembershipPeriods");

        builder.HasKey(e => e.MembershipPeriodId);

        builder.Property(e => e.ExitReason).HasMaxLength(30);

        builder.HasIndex(e => new { e.ConversationId, e.UserId })
            .IsUnique()
            .HasDatabaseName("UX_ChatMembershipPeriods_Open")
            .HasFilter("\"EndSequence\" IS NULL AND \"IsDeleted\" = false");

        builder.HasIndex(e => new { e.ConversationId, e.UserId, e.StartSequence })
            .HasDatabaseName("IX_ChatMembershipPeriods_ConversationId_UserId_StartSequence")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasOne(e => e.Conversation)
            .WithMany(c => c.MembershipPeriods)
            .HasForeignKey(e => e.ConversationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.User)
            .WithMany()
            .HasForeignKey(e => e.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.ClassStudent)
            .WithMany(cs => cs.ChatMembershipPeriods)
            .HasForeignKey(e => e.ClassStudentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

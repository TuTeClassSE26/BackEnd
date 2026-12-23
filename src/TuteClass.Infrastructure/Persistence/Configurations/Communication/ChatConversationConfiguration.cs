using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Communication;

namespace TuteClass.Infrastructure.Persistence.Configurations.Communication;

public class ChatConversationConfiguration : IEntityTypeConfiguration<ChatConversation>
{
    public void Configure(EntityTypeBuilder<ChatConversation> builder)
    {
        builder.ToTable("ChatConversations", table =>
        {
            table.HasCheckConstraint(
                "CK_ChatConversations_KindPair",
                """
                ("Kind" = 'Class' AND "TeacherUserId" IS NULL AND "StudentUserId" IS NULL)
                OR ("Kind" = 'Direct' AND "TeacherUserId" IS NOT NULL AND "StudentUserId" IS NOT NULL)
                """);
        });

        builder.HasKey(e => e.ConversationId);

        builder.Property(e => e.Kind).HasMaxLength(20).IsRequired();
        builder.Property(e => e.Status).HasMaxLength(30).IsRequired();

        builder.HasIndex(e => e.ClassId)
            .IsUnique()
            .HasDatabaseName("UX_ChatConversations_Class_ClassId")
            .HasFilter("\"Kind\" = 'Class' AND \"IsDeleted\" = false");

        builder.HasIndex(e => new { e.ClassId, e.TeacherUserId, e.StudentUserId })
            .IsUnique()
            .HasDatabaseName("UX_ChatConversations_Direct_Pair")
            .HasFilter("\"Kind\" = 'Direct' AND \"IsDeleted\" = false");

        builder.HasIndex(e => new { e.ClassId, e.Kind })
            .HasDatabaseName("IX_ChatConversations_ClassId_Kind")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasOne(e => e.TeacherUser)
            .WithMany()
            .HasForeignKey(e => e.TeacherUserId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(e => e.StudentUser)
            .WithMany()
            .HasForeignKey(e => e.StudentUserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

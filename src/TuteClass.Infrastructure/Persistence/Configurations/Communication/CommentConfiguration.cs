using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Communication;

namespace TuteClass.Infrastructure.Persistence.Configurations.Communication;

public class CommentConfiguration : IEntityTypeConfiguration<Comment>
{
    public void Configure(EntityTypeBuilder<Comment> builder)
    {
        builder.ToTable("Comments");

        builder.HasKey(c => c.CommentId);

        builder.Property(c => c.Content).IsRequired();

        builder.HasIndex(c => c.LessonId)
            .HasDatabaseName("IX_Comments_LessonId")
            .HasFilter("\"LessonId\" IS NOT NULL AND \"IsDeleted\" = false");

        builder.HasIndex(c => c.AssignmentId)
            .HasDatabaseName("IX_Comments_AssignmentId")
            .HasFilter("\"AssignmentId\" IS NOT NULL AND \"IsDeleted\" = false");

        builder.HasIndex(c => c.ParentCommentId)
            .HasDatabaseName("IX_Comments_ParentCommentId")
            .HasFilter("\"ParentCommentId\" IS NOT NULL AND \"IsDeleted\" = false");

        builder.HasOne(c => c.ParentComment)
            .WithMany(c => c.Replies)
            .HasForeignKey(c => c.ParentCommentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Assignments;

namespace TuteClass.Infrastructure.Persistence.Configurations.Assignments;

public class AttemptAnswerAnnotationConfiguration : IEntityTypeConfiguration<AttemptAnswerAnnotation>
{
    public void Configure(EntityTypeBuilder<AttemptAnswerAnnotation> builder)
    {
        builder.ToTable("AttemptAnswerAnnotations");

        builder.HasKey(item => item.AnnotationId);

        builder.Property(item => item.PayloadJson).HasColumnType("jsonb").IsRequired();
        builder.Property(item => item.Revision).IsRequired();

        builder.HasIndex(item => new { item.AttemptId, item.QuestionId, item.AttachmentId })
            .IsUnique()
            .HasDatabaseName("UX_AttemptAnswerAnnotations_Attempt_Question_Attachment")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasOne(item => item.Attempt)
            .WithMany()
            .HasForeignKey(item => item.AttemptId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(item => item.Attachment)
            .WithMany()
            .HasForeignKey(item => item.AttachmentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

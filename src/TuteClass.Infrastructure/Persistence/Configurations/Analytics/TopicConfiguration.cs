using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Analytics;

namespace TuteClass.Infrastructure.Persistence.Configurations.Analytics;

public class TopicConfiguration : IEntityTypeConfiguration<Topic>
{
    public void Configure(EntityTypeBuilder<Topic> builder)
    {
        builder.ToTable("Topics");

        builder.HasKey(t => t.TopicId);

        builder.Property(t => t.TopicName).HasMaxLength(255).IsRequired();
        builder.Property(t => t.Description);

        builder.HasIndex(t => new { t.SubjectId, t.TopicName })
            .IsUnique()
            .HasDatabaseName("UX_Topics_SubjectId_TopicName")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasMany(t => t.QuestionTopics)
            .WithOne(qt => qt.Topic)
            .HasForeignKey(qt => qt.TopicId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(t => t.StudentTopicPerformances)
            .WithOne(p => p.Topic)
            .HasForeignKey(p => p.TopicId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

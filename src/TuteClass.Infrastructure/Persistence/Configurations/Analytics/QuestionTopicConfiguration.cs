using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TuteClass.Domain.Entities.Analytics;

namespace TuteClass.Infrastructure.Persistence.Configurations.Analytics;

public class QuestionTopicConfiguration : IEntityTypeConfiguration<QuestionTopic>
{
    public void Configure(EntityTypeBuilder<QuestionTopic> builder)
    {
        builder.ToTable("QuestionTopics");

        builder.HasKey(qt => qt.QuestionTopicId);

        builder.HasIndex(qt => new { qt.QuestionId, qt.TopicId })
            .IsUnique()
            .HasDatabaseName("UX_QuestionTopics_QuestionId_TopicId")
            .HasFilter("\"IsDeleted\" = false");

        builder.HasIndex(qt => qt.TopicId)
            .HasDatabaseName("IX_QuestionTopics_TopicId")
            .HasFilter("\"IsDeleted\" = false");
    }
}

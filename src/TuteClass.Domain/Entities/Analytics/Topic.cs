using TuteClass.Domain.Common;

namespace TuteClass.Domain.Entities.Analytics;

public class Topic : SoftDeletableEntity
{
    public Guid TopicId { get; set; } = Guid.NewGuid();

    public Guid SubjectId { get; set; }

    public string TopicName { get; set; } = string.Empty;

    public string? Description { get; set; }

    public Subject Subject { get; set; } = null!;

    public ICollection<QuestionTopic> QuestionTopics { get; set; } = [];

    public ICollection<StudentTopicPerformance> StudentTopicPerformances { get; set; } = [];
}

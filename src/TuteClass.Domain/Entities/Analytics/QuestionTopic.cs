using TuteClass.Domain.Common;

namespace TuteClass.Domain.Entities.Analytics;

public class QuestionTopic : SoftDeletableEntity
{
    public Guid QuestionTopicId { get; set; } = Guid.NewGuid();

    public Guid QuestionId { get; set; }

    public Guid TopicId { get; set; }

    public AssignmentQuestion Question { get; set; } = null!;

    public Topic Topic { get; set; } = null!;
}

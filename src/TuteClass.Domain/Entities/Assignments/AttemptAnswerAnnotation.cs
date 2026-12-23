using TuteClass.Domain.Common;

namespace TuteClass.Domain.Entities.Assignments;

public class AttemptAnswerAnnotation : SoftDeletableEntity
{
    public Guid AnnotationId { get; set; } = Guid.NewGuid();

    public Guid AttemptId { get; set; }

    public Guid QuestionId { get; set; }

    public Guid AttachmentId { get; set; }

    public string PayloadJson { get; set; } = "{}";

    public int Revision { get; set; }

    public AssignmentAttempt Attempt { get; set; } = null!;

    public StudentAnswerAttachment Attachment { get; set; } = null!;
}

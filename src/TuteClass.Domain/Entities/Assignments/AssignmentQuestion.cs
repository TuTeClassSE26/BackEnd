using TuteClass.Domain.Common;

namespace TuteClass.Domain.Entities.Assignments;

public class AssignmentQuestion : SoftDeletableEntity
{
    public Guid QuestionId { get; set; } = Guid.NewGuid();

    public Guid AssignmentId { get; set; }

    public string QuestionType { get; set; } = string.Empty;

    public string Content { get; set; } = string.Empty;

    public decimal Score { get; set; }

    public int OrderIndex { get; set; }

    public string? Rubric { get; set; }
    public string? TeacherReferenceJson { get; set; }
    public int? PublishedQuestionVersion { get; set; }
    public string? PublishedSnapshotHash { get; set; }
    public Guid? PublishedVisualOperationId { get; set; }

    public Assignment Assignment { get; set; } = null!;


    public ICollection<AssignmentQuestionOption> Options { get; set; } = [];

    public ICollection<QuestionTopic> QuestionTopics { get; set; } = [];

    public ICollection<StudentAnswer> StudentAnswers { get; set; } = [];
}

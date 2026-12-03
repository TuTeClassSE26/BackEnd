using TuteClass.Domain.Common;
using TuteClass.Domain.Entities.Curriculum;
using TuteClass.Domain.Enums;

namespace TuteClass.Domain.Entities.Assignments;

public class AssignmentQuestion : SoftDeletableEntity
{
    public Guid QuestionId { get; set; } = Guid.NewGuid();

    public Guid AssignmentId { get; set; }

    /// <summary>On a copy given again from the bank: the question of the original assignment (published visual binding).</summary>
    public Guid? SourceQuestionId { get; set; }

    public string QuestionType { get; set; } = string.Empty;

    public string Content { get; set; } = string.Empty;

    public decimal Score { get; set; }

    public int OrderIndex { get; set; }

    public string? Rubric { get; set; }
    public string? TeacherReferenceJson { get; set; }

    /// <summary>Nút kiến thức đã xác nhận. Chương và bài đọc từ cây cha.</summary>
    public Guid? CurriculumNodeId { get; set; }

    public CognitiveLevel? CognitiveLevel { get; set; }

    public QuestionTagSource? TagSource { get; set; }

    public decimal? TagConfidence { get; set; }

    public bool TagConfirmed { get; set; }

    /// <summary>
    /// Optional short answer shown in the learning-path matching game (question ↔ answer) when the correct option is
    /// too long to pair. Set from the learning path; not part of the published assignment snapshot.
    /// </summary>
    public string? MatchingText { get; set; }

    public int? PublishedQuestionVersion { get; set; }
    public string? PublishedSnapshotHash { get; set; }
    public Guid? PublishedVisualOperationId { get; set; }

    public Assignment Assignment { get; set; } = null!;

    public CurriculumNode? CurriculumNode { get; set; }


    public ICollection<AssignmentQuestionOption> Options { get; set; } = [];

    public ICollection<QuestionTopic> QuestionTopics { get; set; } = [];

    public ICollection<StudentAnswer> StudentAnswers { get; set; } = [];
}

using TuteClass.Domain.Common;

namespace TuteClass.Domain.Entities.Assignments;

public class ExamImportQuestionCorrection : AuditableEntity
{
    public Guid CorrectionId { get; set; } = Guid.NewGuid();

    public Guid JobId { get; set; }

    public Guid QuestionId { get; set; }

    public string Content { get; set; } = string.Empty;

    public string QuestionType { get; set; } = "MCQ";

    public decimal Score { get; set; } = 1.0m;

    public int OrderIndex { get; set; }

    /// <summary>
    /// JSON-serialized list of corrected options: OptionId, Content, IsCorrect, OrderIndex.
    /// </summary>
    public string ChoicesJson { get; set; } = "[]";

    public string? Explanation { get; set; }

    public string? Rubric { get; set; }

    public ExamImportJob Job { get; set; } = null!;
}

using TuteClass.Domain.Common;

namespace TuteClass.Domain.Entities.QuestionBank;

public class QuestionBankItem : AuditableEntity
{
    public Guid BankItemId { get; set; } = Guid.NewGuid();

    public Guid TeacherId { get; set; }

    public Guid? SubjectId { get; set; }

    public string Title { get; set; } = string.Empty;

    public string? Description { get; set; }

    public bool IsExamTemplate { get; set; }

    public string? AssignmentType { get; set; }

    public string? Rubric { get; set; }

    public int? DurationMinutes { get; set; }

    public decimal? TotalScore { get; set; }

    public bool AIGenerated { get; set; }

    public TeacherProfile Teacher { get; set; } = null!;

    public Subject? Subject { get; set; }

    public ICollection<QuestionBankAttachment> Attachments { get; set; } = [];

    public ICollection<QuestionBankQuestion> Questions { get; set; } = [];

    public ICollection<Assignment> SourceAssignments { get; set; } = [];
}

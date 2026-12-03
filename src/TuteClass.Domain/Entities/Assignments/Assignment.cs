using TuteClass.Domain.Common;
using TuteClass.Domain.Entities.Schedules;

namespace TuteClass.Domain.Entities.Assignments;

public class Assignment : AuditableEntity
{
    public Guid? FolderId { get; set; }
    public AssignmentFolder? Folder { get; set; }
    // Bank membership is deliberately independent of the system-wide soft-delete filter.
    public bool IsRemovedFromBank { get; set; }
    public DateTime? BankRemovedAt { get; set; }
    public Guid? BankRemovedByUserId { get; set; }
    public Guid ConcurrencyToken { get; set; } = Guid.NewGuid();

    public Guid AssignmentId { get; set; } = Guid.NewGuid();

    public Guid ClassId { get; set; }

    public Guid? LessonId { get; set; }

    public Guid? SessionId { get; set; }

    public string Title { get; set; } = string.Empty;

    public string? Description { get; set; }

    public bool IsExam { get; set; }

    public string? AssignmentType { get; set; }

    public bool AllowLateSubmission { get; set; }

    public bool AIGenerated { get; set; }

    public DateTime? Deadline { get; set; }

    public int? DurationMinutes { get; set; }

    public decimal? TotalScore { get; set; }

    public Guid CreatedByTeacherId { get; set; }

    public Guid? SourceBankItemId { get; set; }

    /// <summary>
    /// Set on a copy given again from the assignment bank: the original (root) assignment, never another copy.
    /// Copies stay out of the bank; figures and published visuals are read through the original's import job.
    /// </summary>
    public Guid? SourceAssignmentId { get; set; }

    public Assignment? SourceAssignment { get; set; }

    public string Status { get; set; } = string.Empty;

    public ClassEntity Class { get; set; } = null!;

    public Lesson? Lesson { get; set; }

    public ClassSession? Session { get; set; }

    public TeacherProfile CreatedByTeacher { get; set; } = null!;

    public QuestionBankItem? SourceBankItem { get; set; }

    public ICollection<AssignmentAttachment> Attachments { get; set; } = [];

    public ICollection<AssignmentQuestion> Questions { get; set; } = [];

    public ICollection<AssignmentSubmission> Submissions { get; set; } = [];

    public ICollection<AssignmentAttempt> Attempts { get; set; } = [];

    public ICollection<Comment> Comments { get; set; } = [];
}

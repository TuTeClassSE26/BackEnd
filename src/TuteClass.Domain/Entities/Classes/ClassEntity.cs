using TuteClass.Domain.Common;
using TuteClass.Domain.Enums;

namespace TuteClass.Domain.Entities.Classes;

public class ClassEntity : AuditableEntity
{
    public Guid ClassId { get; set; } = Guid.NewGuid();

    public Guid TeacherId { get; set; }

    public Guid SubjectId { get; set; }

    public string ClassName { get; set; } = string.Empty;

    public string NormalizedClassName { get; set; } = string.Empty;

    public string? ImageUrl { get; set; }

    /// <summary>
    /// Cấp lớp: "Grade6"…"Grade12", "University", "College", "Other" — xem <c>ClassGradeLevels</c>.
    /// </summary>
    public string GradeLevel { get; set; } = string.Empty;

    public string? Description { get; set; }

    public string FeeType { get; set; } = string.Empty;

    public decimal FeeAmount { get; set; }

    public string Status { get; set; } = string.Empty;

    /// <summary>Lý do quản trị viên huỷ lớp; chỉ có giá trị khi <see cref="Status"/> là Cancelled.</summary>
    public string? CancelReason { get; set; }

    /// <summary>Kỳ chứa lớp (null = chưa xếp kỳ).</summary>
    public Guid? TermId { get; set; }

    public TeacherProfile Teacher { get; set; } = null!;

    public Subject Subject { get; set; } = null!;

    public ClassTerm? Term { get; set; }

    public ClassSettings? ClassSettings { get; set; }

    public ICollection<ClassStudent> ClassStudents { get; set; } = [];

    public ICollection<ClassInvitation> ClassInvitations { get; set; } = [];

    public ICollection<ClassNote> ClassNotes { get; set; } = [];

    public ICollection<ClassTodo> ClassTodos { get; set; } = [];

    public ICollection<SchedulePattern> SchedulePatterns { get; set; } = [];

    public ICollection<ClassSession> ClassSessions { get; set; } = [];

    public ICollection<Assignment> Assignments { get; set; } = [];

    public ICollection<LearningMaterial> LearningMaterials { get; set; } = [];

    public ICollection<TuitionInvoice> TuitionInvoices { get; set; } = [];

    public ICollection<StudentRiskAlert> StudentRiskAlerts { get; set; } = [];

    public ICollection<ChatConversation> ChatConversations { get; set; } = [];
}

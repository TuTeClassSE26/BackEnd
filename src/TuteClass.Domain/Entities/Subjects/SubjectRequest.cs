using TuteClass.Domain.Common;

namespace TuteClass.Domain.Entities.Subjects;

public class SubjectRequest : SoftDeletableEntity
{
    public Guid SubjectRequestId { get; set; } = Guid.NewGuid();

    public Guid RequestedByTeacherId { get; set; }

    public string SubjectName { get; set; } = string.Empty;

    public string NormalizedName { get; set; } = string.Empty;

    public string? Description { get; set; }

    public string Status { get; set; } = string.Empty;

    public Guid? ReviewedByAdminId { get; set; }

    public DateTime? ReviewedAt { get; set; }

    public string? ReviewNote { get; set; }

    public Guid? ApprovedSubjectId { get; set; }

    public TeacherProfile RequestedByTeacher { get; set; } = null!;

    public User? ReviewedByAdmin { get; set; }

    public Subject? ApprovedSubject { get; set; }
}

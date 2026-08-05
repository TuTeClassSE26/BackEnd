using TuteClass.Domain.Common;

namespace TuteClass.Domain.Entities.Subjects;

public class TeacherSubject : SoftDeletableEntity
{
    public Guid TeacherSubjectId { get; set; } = Guid.NewGuid();

    public Guid TeacherId { get; set; }

    public Guid SubjectId { get; set; }

    public bool IsPrimary { get; set; }

    public TeacherProfile Teacher { get; set; } = null!;

    public Subject Subject { get; set; } = null!;
}

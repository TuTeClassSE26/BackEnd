using TuteClass.Domain.Common;

namespace TuteClass.Domain.Entities.Schedules;

public class Lesson : SoftDeletableEntity
{
    public DateTime? AttendanceOpenedAt { get; set; }
    public DateTime? AttendanceSavedAt { get; set; }
    public Guid? AttendanceSavedByUserId { get; set; }
    public int AttendanceVersion { get; set; }
    public ICollection<LessonAttendanceStudent> AttendanceStudents { get; set; } = [];

    public Guid LessonId { get; set; } = Guid.NewGuid();

    public Guid SessionId { get; set; }

    public string Title { get; set; } = string.Empty;

    public string? ContentSummary { get; set; }

    public string? TeacherNote { get; set; }

    public ClassSession Session { get; set; } = null!;

    public ICollection<Attendance> Attendances { get; set; } = [];

    public ICollection<LearningMaterial> LearningMaterials { get; set; } = [];

    public ICollection<Assignment> Assignments { get; set; } = [];

    public ICollection<Comment> Comments { get; set; } = [];
}

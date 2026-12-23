using TuteClass.Domain.Common;
using TuteClass.Domain.Enums;

namespace TuteClass.Domain.Entities.Schedules;

public class Attendance : SoftDeletableEntity
{
    public Guid AttendanceId { get; set; } = Guid.NewGuid();

    public Guid LessonId { get; set; }

    public Guid StudentId { get; set; }

    public string Status { get; set; } = AttendanceStatus.Present.ToString();

    public string? Reason { get; set; }

    public DateTime? CheckedAt { get; set; }

    public Lesson Lesson { get; set; } = null!;

    public StudentProfile Student { get; set; } = null!;
}

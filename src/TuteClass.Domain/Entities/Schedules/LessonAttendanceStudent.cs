namespace TuteClass.Domain.Entities.Schedules;

public class LessonAttendanceStudent
{
    public Guid LessonId { get; set; }
    public Guid StudentId { get; set; }
    public Lesson Lesson { get; set; } = null!;
    public Users.StudentProfile Student { get; set; } = null!;
}

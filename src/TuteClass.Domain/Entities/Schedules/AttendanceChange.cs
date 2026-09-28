namespace TuteClass.Domain.Entities.Schedules;

public class AttendanceChange
{
    public Guid AttendanceChangeId { get; set; } = Guid.NewGuid();
    public Guid LessonId { get; set; }
    public Guid StudentId { get; set; }
    public string? FromStatus { get; set; }
    public string ToStatus { get; set; } = null!;
    public Guid ChangedByUserId { get; set; }
    public DateTime ChangedAt { get; set; }
    public int Version { get; set; }
}

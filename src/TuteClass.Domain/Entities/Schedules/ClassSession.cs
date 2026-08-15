using TuteClass.Domain.Common;
using TuteClass.Domain.Enums;

namespace TuteClass.Domain.Entities.Schedules;

public class ClassSession : SoftDeletableEntity
{
    public Guid SessionId { get; set; } = Guid.NewGuid();

    public Guid ClassId { get; set; }

    public Guid? PatternId { get; set; }

    public DateTime StartDateTime { get; set; }

    public DateTime EndDateTime { get; set; }

    public string? Location { get; set; }

    public string? MeetingLink { get; set; }

    public string Status { get; set; } = SessionStatus.Scheduled.ToString();

    public string? CancellationReason { get; set; }

    public ClassEntity Class { get; set; } = null!;

    public SchedulePattern? Pattern { get; set; }

    public Lesson? Lesson { get; set; }
}

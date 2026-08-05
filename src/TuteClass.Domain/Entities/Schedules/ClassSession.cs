using TuteClass.Domain.Common;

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

    public string Status { get; set; } = string.Empty;

    public ClassEntity Class { get; set; } = null!;

    public SchedulePattern? Pattern { get; set; }

    public ICollection<Lesson> Lessons { get; set; } = [];
}

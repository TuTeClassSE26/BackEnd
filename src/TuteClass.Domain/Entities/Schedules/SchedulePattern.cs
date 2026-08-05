using TuteClass.Domain.Common;

namespace TuteClass.Domain.Entities.Schedules;

public class SchedulePattern : SoftDeletableEntity
{
    public Guid PatternId { get; set; } = Guid.NewGuid();

    public Guid ClassId { get; set; }

    public string DaysOfWeek { get; set; } = string.Empty;

    public string StartTime { get; set; } = string.Empty;

    public string EndTime { get; set; } = string.Empty;

    public DateTime StartDate { get; set; }

    public DateTime? EndDate { get; set; }

    public ClassEntity Class { get; set; } = null!;

    public ICollection<ClassSession> ClassSessions { get; set; } = [];
}

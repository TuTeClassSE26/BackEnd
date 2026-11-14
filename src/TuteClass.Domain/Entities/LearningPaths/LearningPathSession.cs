using TuteClass.Domain.Common;

namespace TuteClass.Domain.Entities.LearningPaths;

/// <summary>One study session (buổi) placed on a concrete date.</summary>
public class LearningPathSession : SoftDeletableEntity
{
    public Guid SessionId { get; set; } = Guid.NewGuid();
    public Guid StageId { get; set; }

    /// <summary>Global order inside the path, 1-based.</summary>
    public int OrderIndex { get; set; }

    public int WeekIndex { get; set; }
    public DateOnly ScheduledDate { get; set; }
    public int Minutes { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Goal { get; set; }

    public LearningPathStage Stage { get; set; } = null!;
    public ICollection<LearningPathActivity> Activities { get; set; } = [];
}

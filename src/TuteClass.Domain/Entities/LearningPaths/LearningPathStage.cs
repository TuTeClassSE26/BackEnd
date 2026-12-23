using TuteClass.Domain.Common;
using TuteClass.Domain.Enums;

namespace TuteClass.Domain.Entities.LearningPaths;

/// <summary>One lesson (curriculum node of type Lesson) of the path, or the final test stage.</summary>
public class LearningPathStage : SoftDeletableEntity
{
    public Guid StageId { get; set; } = Guid.NewGuid();
    public Guid LearningPathId { get; set; }
    public int OrderIndex { get; set; }

    /// <summary>Lesson node; null for the final test stage.</summary>
    public Guid? CurriculumNodeId { get; set; }

    public string Title { get; set; } = string.Empty;
    public string? ChapterName { get; set; }

    /// <summary>One of <see cref="StageStrategies"/>.</summary>
    public string Strategy { get; set; } = StageStrategies.Consolidate;

    /// <summary>Lesson mastery (%) when the plan was built; null = not enough data.</summary>
    public decimal? BaselinePercent { get; set; }

    public int BaselineQuestionCount { get; set; }

    /// <summary>Short machine-generated reason, e.g. "Nhận biết 40% trên 5 câu".</summary>
    public string? StrategyReason { get; set; }

    /// <summary>Lesson result (%) in the pre-test; null until the pre-test is done or when it had no question here.</summary>
    public decimal? PreTestPercent { get; set; }

    public int PreTestQuestionCount { get; set; }

    /// <summary>True when the pre-test changed <see cref="Strategy"/> and the stage activities were rebuilt.</summary>
    public bool AdjustedByPreTest { get; set; }

    /// <summary>How many remedial sessions were inserted after a failed checkpoint (max 1 for now).</summary>
    public int RemedialCount { get; set; }

    public LearningPath LearningPath { get; set; } = null!;
    public ICollection<LearningPathSession> Sessions { get; set; } = [];
}

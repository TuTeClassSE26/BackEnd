using TuteClass.Domain.Common;
using TuteClass.Domain.Enums;

namespace TuteClass.Domain.Entities.LearningPaths;

/// <summary>
/// One game-like task (flashcard deck, matching, quiz, checkpoint, final test). <see cref="ContentJson"/> keeps the
/// full content INCLUDING answers; the student API strips the answers before returning it.
/// </summary>
public class LearningPathActivity : SoftDeletableEntity
{
    public Guid ActivityId { get; set; } = Guid.NewGuid();
    public Guid SessionId { get; set; }

    /// <summary>Denormalised for fast "next activity" queries.</summary>
    public Guid LearningPathId { get; set; }

    /// <summary>Global order inside the path, 1-based. Activities unlock strictly in this order.</summary>
    public int OrderIndex { get; set; }

    /// <summary>One of <see cref="LearningActivityKinds"/>.</summary>
    public string Kind { get; set; } = LearningActivityKinds.Quiz;

    public string Title { get; set; } = string.Empty;
    public string? Instructions { get; set; }

    /// <summary>Main cognitive level targeted; null = mixed.</summary>
    public CognitiveLevel? TargetLevel { get; set; }

    public int EstimatedMinutes { get; set; }

    /// <summary>Questions / cards / pairs requested by the planner.</summary>
    public int RequestedItemCount { get; set; }

    /// <summary>How many requested items could not be filled (no tagged bank question). Teacher may fill them with AI.</summary>
    public int MissingItemCount { get; set; }

    /// <summary>0 for non-gated activities.</summary>
    public decimal PassThresholdPercent { get; set; }

    public int MaxAttempts { get; set; } = 1;
    public int HintsAllowed { get; set; }

    /// <summary>When passed, the remaining activities of the same stage are skipped (EXTEND strategy).</summary>
    public bool CanTestOut { get; set; }

    /// <summary>Hard Vận dụng set of an EXTEND lesson: a passed test-out skips the rest of the stage but not this.</summary>
    public bool IsChallenge { get; set; }

    public int XpReward { get; set; }

    /// <summary>jsonb; shape depends on <see cref="Kind"/>. See LEARNING_PATH.md.</summary>
    public string ContentJson { get; set; } = "{}";

    /// <summary>One of <see cref="LearningContentSources"/>.</summary>
    public string ContentSource { get; set; } = LearningContentSources.Curriculum;

    // ── Student progress (the path belongs to exactly one student) ───────────
    public string Status { get; set; } = LearningActivityStatuses.Locked;
    public int AttemptCount { get; set; }
    public decimal? BestScorePercent { get; set; }
    public decimal? LastScorePercent { get; set; }
    public bool? Passed { get; set; }

    /// <summary>jsonb with the last graded result (per-question correctness), used by the improvement report.</summary>
    public string? LastResultJson { get; set; }

    public DateTime? CompletedAt { get; set; }

    public LearningPathSession Session { get; set; } = null!;
}

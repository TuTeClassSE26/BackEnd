using TuteClass.Domain.Common;
using TuteClass.Domain.Enums;

namespace TuteClass.Domain.Entities.LearningPaths;

/// <summary>
/// Personal learning path of one student in one class. Built by <c>LearningPathPlanner</c> from mastery data and the
/// teacher's schedule (weeks, weekdays, minutes per session). Progress is stored on the activities because a path
/// belongs to exactly one student.
/// </summary>
public class LearningPath : AuditableEntity
{
    public Guid LearningPathId { get; set; } = Guid.NewGuid();
    public Guid ClassId { get; set; }
    public Guid StudentId { get; set; }
    public Guid SubjectId { get; set; }
    public Guid TeacherId { get; set; }

    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }

    /// <summary>One of <see cref="LearningPathGoals"/>.</summary>
    public string Goal { get; set; } = LearningPathGoals.Auto;

    /// <summary>One of <see cref="LearningPathStatuses"/>.</summary>
    public string Status { get; set; } = LearningPathStatuses.Draft;

    /// <summary>One of <see cref="LearnerTiers"/>, computed at creation time.</summary>
    public string LearnerTier { get; set; } = LearnerTiers.InsufficientData;

    public DateOnly StartDate { get; set; }
    public int Weeks { get; set; }

    /// <summary>Comma separated ISO weekdays: 1 = Monday … 7 = Sunday.</summary>
    public string Weekdays { get; set; } = string.Empty;

    public int SessionMinutes { get; set; }

    /// <summary>Mastery numbers the plan was built on (jsonb). Used later to measure improvement.</summary>
    public string BaselineJson { get; set; } = "{}";

    /// <summary>SHA-256 of the planner input; lets callers detect that the data changed since the plan was made.</summary>
    public string InputHash { get; set; } = string.Empty;

    /// <summary>Teacher-facing explanation of why the plan looks like this (AI or template).</summary>
    public string? Rationale { get; set; }

    /// <summary>True when AI enrichment succeeded at least once; false = curriculum fallback content only.</summary>
    public bool AiEnriched { get; set; }

    /// <summary>True when the first stage is a PRE_TEST (same blueprint as the final test).</summary>
    public bool HasPreTest { get; set; }

    /// <summary>Pre-test and final test use LearningPathPlanner.AdvancedTestMixPercent (advanced path).</summary>
    public bool AdvancedTests { get; set; }

    public DateTime? PublishedAt { get; set; }
    public DateTime? CompletedAt { get; set; }

    public ICollection<LearningPathStage> Stages { get; set; } = [];
}

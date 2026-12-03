using TuteClass.Domain.Common;
using TuteClass.Domain.Enums;

namespace TuteClass.Domain.Entities.LearningPaths;

/// <summary>
/// A question of the shared learning-path bank ("Kho chung"): owned by no teacher, read by every teacher's learning
/// paths next to the questions of their own assignments. Always tagged (knowledge node + cognitive level) and
/// MCQ / TRUE_FALSE. Filled by the seeder; teachers do not edit it.
/// </summary>
public class LearningSharedQuestion : SoftDeletableEntity
{
    public Guid QuestionId { get; set; } = Guid.NewGuid();

    /// <summary>Knowledge node (CurriculumNodeType.Knowledge).</summary>
    public Guid KnowledgeNodeId { get; set; }

    public CognitiveLevel CognitiveLevel { get; set; }

    /// <summary>MCQ or TRUE_FALSE.</summary>
    public string QuestionType { get; set; } = string.Empty;

    public string Content { get; set; } = string.Empty;

    /// <summary>Short answer for the matching game (MCQ only).</summary>
    public string? MatchingText { get; set; }

    /// <summary>Group the question came from (a lesson or chapter-review page), for display.</summary>
    public string? SourceTitle { get; set; }

    public string? SourceUrl { get; set; }

    public int OrderIndex { get; set; }

    public ICollection<LearningSharedQuestionOption> Options { get; set; } = [];
}

public class LearningSharedQuestionOption : SoftDeletableEntity
{
    public Guid OptionId { get; set; } = Guid.NewGuid();

    public Guid QuestionId { get; set; }

    public string Content { get; set; } = string.Empty;

    public bool IsCorrect { get; set; }

    public int OrderIndex { get; set; }

    public LearningSharedQuestion Question { get; set; } = null!;
}

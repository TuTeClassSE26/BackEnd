using TuteClass.Domain.Common;
using TuteClass.Domain.Enums;

namespace TuteClass.Domain.Entities.LearningPaths;

/// <summary>
/// A teacher's card for one knowledge node of the curriculum. One card feeds three games of a learning path:
/// flashcard (term ↔ definition), matching (term ↔ <see cref="MatchText"/> or the definition) and fill-in-the-blank
/// (the definition with <see cref="BlankKeyword"/> blanked out). Only approved cards go into a path.
/// </summary>
public class LearningKnowledgeCard : SoftDeletableEntity
{
    public Guid CardId { get; set; } = Guid.NewGuid();

    /// <summary>Owner; null = a card of the shared bank ("Kho chung"), read by every teacher and edited by none.</summary>
    public Guid? TeacherId { get; set; }

    public bool IsShared => TeacherId is null;

    /// <summary>Knowledge node (CurriculumNodeType.Knowledge).</summary>
    public Guid KnowledgeNodeId { get; set; }

    public string Term { get; set; } = string.Empty;

    public string Definition { get; set; } = string.Empty;

    /// <summary>Short right-hand text for the matching game; the definition is used when empty.</summary>
    public string? MatchText { get; set; }

    /// <summary>Word or phrase of <see cref="Definition"/> hidden in the fill-in-the-blank game.</summary>
    public string? BlankKeyword { get; set; }

    public string? Example { get; set; }

    public string? CommonMistake { get; set; }

    public string? Hint { get; set; }

    /// <summary>TEACHER or AI (drafted by AI, then reviewed by the teacher).</summary>
    public string Source { get; set; } = KnowledgeCardSources.Teacher;

    public bool IsApproved { get; set; }
}

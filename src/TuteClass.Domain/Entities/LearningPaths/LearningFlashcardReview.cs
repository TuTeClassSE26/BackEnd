namespace TuteClass.Domain.Entities.LearningPaths;

/// <summary>
/// Spaced-repetition (Leitner) state of one flashcard for the path's student. Created when the student finishes a
/// FLASHCARD activity; moved between boxes by <c>LearningFlashcardScheduler</c>.
/// </summary>
public class LearningFlashcardReview
{
    public Guid ReviewId { get; set; } = Guid.NewGuid();
    public Guid LearningPathId { get; set; }
    public Guid ActivityId { get; set; }

    /// <summary>Card id inside the activity ContentJson.</summary>
    public Guid CardId { get; set; }

    public Guid? KnowledgeNodeId { get; set; }

    /// <summary>1 … 5. Box 1 = review tomorrow, box 5 = review in two weeks.</summary>
    public int Box { get; set; } = 1;

    public DateOnly DueDate { get; set; }
    public int ReviewCount { get; set; }
    public int LapseCount { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? LastReviewedAt { get; set; }
}

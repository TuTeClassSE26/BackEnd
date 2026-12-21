using TuteClass.Application.Services.LearningPaths.Content;

namespace TuteClass.Application.IRepository;

/// <summary>Persistence port for the LearningPath aggregate (path → stages → sessions → activities).</summary>
public interface ILearningPathRepository
{
    Task AddAsync(LearningPath path, CancellationToken cancellationToken = default);

    /// <summary>Tracked, with the whole tree loaded.</summary>
    Task<LearningPath?> GetTreeAsync(Guid learningPathId, CancellationToken cancellationToken = default);

    Task<Guid?> GetPathIdOfActivityAsync(Guid activityId, CancellationToken cancellationToken = default);

    /// <summary>Tracked spaced-repetition rows of a path.</summary>
    Task<IReadOnlyList<LearningFlashcardReview>> GetFlashcardReviewsAsync(
        Guid learningPathId, CancellationToken cancellationToken = default);

    Task AddFlashcardReviewsAsync(
        IEnumerable<LearningFlashcardReview> reviews, CancellationToken cancellationToken = default);

    /// <summary>No tracking, whole tree, newest first.</summary>
    Task<IReadOnlyList<LearningPath>> ListForStudentInClassAsync(
        Guid classId,
        Guid studentId,
        CancellationToken cancellationToken = default);

    /// <summary>No tracking, whole tree, newest first.</summary>
    Task<IReadOnlyList<LearningPath>> ListForStudentAsync(
        Guid studentId,
        IReadOnlyCollection<string> statuses,
        CancellationToken cancellationToken = default);

    /// <summary>No tracking, whole tree, newest first. Optional class / status filters.</summary>
    Task<IReadOnlyList<LearningPath>> ListForTeacherAsync(
        Guid teacherId,
        Guid? classId,
        IReadOnlyCollection<string>? statuses,
        CancellationToken cancellationToken = default);

    Task<TuteClass.Application.Services.LearningPaths.Models.LearningPathDisplayNames> GetDisplayNamesAsync(
        IReadOnlyCollection<Guid> classIds,
        IReadOnlyCollection<Guid> studentIds,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Tag-confirmed MCQ / TRUE_FALSE questions on <paramref name="knowledgeNodeIds"/> from non-draft assignments
    /// created by <paramref name="teacherId"/>, then the shared bank (<c>LearningSharedQuestions</c>, <c>IsShared</c>).
    /// <c>SeenByStudent</c> = the student already answered it.
    /// </summary>
    Task<IReadOnlyList<BankQuestionCandidate>> GetBankQuestionCandidatesAsync(
        Guid teacherId,
        IReadOnlyCollection<Guid> knowledgeNodeIds,
        Guid studentId,
        CancellationToken cancellationToken = default);

    /// <summary>Tracked bank question, only when it belongs to an assignment created by <paramref name="teacherId"/>.</summary>
    Task<AssignmentQuestion?> GetTeacherBankQuestionAsync(
        Guid teacherId, Guid questionId, CancellationToken cancellationToken = default);

    // ── Templates ("Kho lộ trình mẫu") ──────────────────────────────────────

    Task AddTemplateAsync(LearningPathTemplate template, CancellationToken cancellationToken = default);

    /// <summary>No tracking, newest first. A grade filter also lets templates without a grade (old rows) through.</summary>
    Task<IReadOnlyList<LearningPathTemplate>> ListTemplatesAsync(
        Guid teacherId, Guid? subjectId, string? gradeLevel, CancellationToken cancellationToken = default);

    /// <summary>Tracked.</summary>
    Task<LearningPathTemplate?> GetTemplateAsync(Guid templateId, CancellationToken cancellationToken = default);

    // ── Knowledge cards ─────────────────────────────────────────────────────

    /// <summary>
    /// Approved cards on <paramref name="knowledgeNodeIds"/>: the teacher's own, then the shared bank (TeacherId null);
    /// oldest first inside each group (stable order).
    /// </summary>
    Task<IReadOnlyList<KnowledgeCardCandidate>> GetApprovedKnowledgeCardsAsync(
        Guid teacherId, IReadOnlyCollection<Guid> knowledgeNodeIds, CancellationToken cancellationToken = default);

    /// <summary>No tracking: every card (approved or not) of the teacher on the nodes, then the approved shared cards.</summary>
    Task<IReadOnlyList<LearningKnowledgeCard>> ListKnowledgeCardsAsync(
        Guid teacherId, IReadOnlyCollection<Guid> knowledgeNodeIds, CancellationToken cancellationToken = default);

    /// <summary>Tracked.</summary>
    Task<LearningKnowledgeCard?> GetKnowledgeCardAsync(Guid cardId, CancellationToken cancellationToken = default);

    Task AddKnowledgeCardsAsync(IEnumerable<LearningKnowledgeCard> cards, CancellationToken cancellationToken = default);
}

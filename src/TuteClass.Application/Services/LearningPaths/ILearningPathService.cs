using TuteClass.Application.Services.LearningPaths.Content;
using TuteClass.Application.Services.LearningPaths.Models;

namespace TuteClass.Application.Services.LearningPaths;

public interface ILearningPathService
{
    // ── Teacher ─────────────────────────────────────────────────────────────

    /// <summary>
    /// Strategy per lesson for the wizard. Without <paramref name="nodeIds"/> it returns the lessons the student has
    /// data on, weakest first.
    /// </summary>
    Task<LearningPathSuggestionDto> GetSuggestionAsync(
        Guid classId, Guid studentId, IReadOnlyList<Guid>? nodeIds, CancellationToken cancellationToken = default);

    Task<LearningPathDetailDto> CreateAsync(
        Guid classId, Guid studentId, CreateLearningPathInput input, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<LearningPathSummaryDto>> ListForStudentAsync(
        Guid classId, Guid studentId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Every path of the current teacher (optionally one class / one status) with the student's current position,
    /// schedule lag and failed checkpoints — the "Quản lý lộ trình" page.
    /// </summary>
    Task<IReadOnlyList<LearningPathTrackingDto>> ListForTeacherAsync(
        Guid? classId, string? status, CancellationToken cancellationToken = default);

    Task<LearningPathDetailDto> GetForTeacherAsync(Guid learningPathId, CancellationToken cancellationToken = default);

    /// <summary>Best effort: replaces curriculum flashcards and session texts with AI content (untouched activities only).</summary>
    Task<LearningPathDetailDto> EnrichWithAiAsync(Guid learningPathId, CancellationToken cancellationToken = default);

    /// <summary>Step-by-step hints for quiz questions of untouched activities that allow hints.</summary>
    Task<LearningPathAiFillResultDto> GenerateHintsWithAiAsync(Guid learningPathId, CancellationToken cancellationToken = default);

    /// <summary>Generates verified MCQs for untouched activities whose bank questions ran short.</summary>
    Task<LearningPathAiFillResultDto> FillMissingQuestionsWithAiAsync(Guid learningPathId, CancellationToken cancellationToken = default);

    Task<LearningPathDetailDto> UpdateActivityAsync(
        Guid activityId, UpdateLearningActivityInput input, CancellationToken cancellationToken = default);

    Task<LearningPathDetailDto> ReplaceQuestionsAsync(
        Guid activityId, IReadOnlyList<Guid>? questionIds, bool refill, CancellationToken cancellationToken = default);

    /// <summary>Bank questions that fit the activity, with the level blueprint and flags (already used / seen).</summary>
    Task<ActivityBankDto> GetActivityBankAsync(Guid activityId, CancellationToken cancellationToken = default);

    Task<LearningPathDetailDto> AddBankQuestionsAsync(
        Guid activityId, IReadOnlyList<Guid> bankQuestionIds, CancellationToken cancellationToken = default);

    /// <summary>Fills only the missing slots of one activity from the bank, following its level blueprint.</summary>
    Task<BankFillResultDto> FillActivityFromBankAsync(Guid activityId, CancellationToken cancellationToken = default);

    /// <summary>Same as <see cref="FillActivityFromBankAsync"/> for every untouched activity of the path.</summary>
    Task<BankFillResultDto> FillPathFromBankAsync(Guid learningPathId, CancellationToken cancellationToken = default);

    Task<LearningPathDetailDto> SetFlashcardsAsync(
        Guid activityId, IReadOnlyList<FlashcardInput> cards, CancellationToken cancellationToken = default);

    Task<LearningPathDetailDto> PublishAsync(Guid learningPathId, CancellationToken cancellationToken = default);

    Task<LearningPathDetailDto> ArchiveAsync(Guid learningPathId, CancellationToken cancellationToken = default);

    Task DeleteAsync(Guid learningPathId, CancellationToken cancellationToken = default);

    // ── Student ─────────────────────────────────────────────────────────────

    Task<IReadOnlyList<LearningPathSummaryDto>> ListMineAsync(CancellationToken cancellationToken = default);

    Task<LearningPathDetailDto> GetMineAsync(Guid learningPathId, CancellationToken cancellationToken = default);

    Task<SubmitActivityResultDto> SubmitActivityAsync(
        Guid activityId, ActivitySubmission submission, CancellationToken cancellationToken = default);

    /// <summary>Instant per-answer feedback for QUIZ / MATCHING; records nothing.</summary>
    Task<IReadOnlyList<CheckedItem>> CheckActivityAsync(
        Guid activityId, ActivitySubmission submission, CancellationToken cancellationToken = default);

    Task<FlashcardReviewQueueDto> GetDueFlashcardsAsync(Guid learningPathId, CancellationToken cancellationToken = default);

    Task<FlashcardReviewResultDto> ReviewFlashcardAsync(
        Guid learningPathId, Guid cardId, bool remembered, CancellationToken cancellationToken = default);

    // ── Both ────────────────────────────────────────────────────────────────

    /// <summary>Baseline vs checkpoint vs final test per lesson. Teacher of the class or the student themself.</summary>
    Task<LearningPathReportDto> GetReportAsync(Guid learningPathId, CancellationToken cancellationToken = default);
}

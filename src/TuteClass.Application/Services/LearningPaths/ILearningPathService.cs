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

    /// <summary>Replaces the pairs of an untouched matching activity; the activity then has exactly these pairs.</summary>
    Task<LearningPathDetailDto> SetMatchingAsync(
        Guid activityId, IReadOnlyList<MatchingPairInput> pairs, CancellationToken cancellationToken = default);

    /// <summary>
    /// Fills what is missing (knowledge cards → bank → AI, best effort), drops activities that are still empty and
    /// publishes. Never refuses because of missing questions: the result lists what went out short.
    /// </summary>
    /// <param name="topUp">False: publish with the current questions (no bank / AI top-up), short activities stay short.</param>
    Task<LearningPathPublishResultDto> PublishAsync(Guid learningPathId, bool topUp = true, CancellationToken cancellationToken = default);

    /// <summary>Rebuilds untouched flashcard / matching activities from the teacher's approved knowledge cards.</summary>
    Task<KnowledgeCardRefreshResultDto> RefreshCardsAsync(Guid learningPathId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Short answer of a quiz question in the matching game. Saved in the activity and, for bank questions, on the bank
    /// question so later paths reuse it. Null / empty clears it.
    /// </summary>
    Task<LearningPathDetailDto> SetQuestionMatchTextAsync(
        Guid activityId, Guid questionId, string? matchText, CancellationToken cancellationToken = default);

    Task<LearningPathDetailDto> RenameAsync(Guid learningPathId, string title, CancellationToken cancellationToken = default);

    /// <summary>Brings a hidden (ARCHIVED) path back: PUBLISHED, or COMPLETED when it had been finished.</summary>
    Task<LearningPathDetailDto> UnarchiveAsync(Guid learningPathId, CancellationToken cancellationToken = default);

    /// <summary>Runs an activity edit operation on the activities of a template (see the service for how).</summary>
    Task<T> InTemplateScopeAsync<T>(Guid templateId, Func<Task<T>> action, CancellationToken cancellationToken = default);

    Task<LearningPathDetailDto> ArchiveAsync(Guid learningPathId, CancellationToken cancellationToken = default);

    Task DeleteAsync(Guid learningPathId, CancellationToken cancellationToken = default);

    // ── Templates ("Kho lộ trình mẫu") ──────────────────────────────────────

    Task<LearningPathTemplateDto> SaveAsTemplateAsync(
        Guid learningPathId, SaveLearningPathTemplateInput input, CancellationToken cancellationToken = default);

    /// <param name="classId">When given, only the templates of that class's subject (the ones that can be given to it).</param>
    Task<IReadOnlyList<LearningPathTemplateDto>> ListTemplatesAsync(
        Guid? subjectId, Guid? classId, CancellationToken cancellationToken = default);

    /// <summary>The template as a read-only path (stages, sessions, tasks) for the "Chi tiết" popup; nothing is saved.</summary>
    Task<LearningPathDetailDto> GetTemplateDetailAsync(Guid templateId, CancellationToken cancellationToken = default);

    Task<LearningPathTemplateDto> RenameTemplateAsync(
        Guid templateId, SaveLearningPathTemplateInput input, CancellationToken cancellationToken = default);

    Task DeleteTemplateAsync(Guid templateId, CancellationToken cancellationToken = default);

    /// <summary>New DRAFT path for the student from a template (same subject as the class).</summary>
    Task<LearningPathDetailDto> ApplyTemplateAsync(
        Guid templateId, Guid classId, Guid studentId, ApplyLearningPathTemplateInput input,
        CancellationToken cancellationToken = default);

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

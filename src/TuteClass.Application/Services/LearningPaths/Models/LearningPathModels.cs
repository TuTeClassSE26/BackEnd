namespace TuteClass.Application.Services.LearningPaths.Models;

// ── Inputs ──────────────────────────────────────────────────────────────────

/// <param name="NodeIds">Curriculum nodes picked by the teacher: Chapter (expands to its lessons), Lesson, or Knowledge (→ its lesson).</param>
/// <param name="Weekdays">ISO weekdays, 1 = Thứ 2 … 7 = Chủ nhật.</param>
public sealed record CreateLearningPathInput(
    string? Title,
    string? Description,
    IReadOnlyList<Guid> NodeIds,
    string? Goal,
    DateOnly StartDate,
    int Weeks,
    IReadOnlyList<int> Weekdays,
    int SessionMinutes,
    bool? IncludePreTest = null);

/// <summary>Teacher edits of an activity nobody has started. Null = keep.</summary>
public sealed record UpdateLearningActivityInput(
    string? Title,
    string? Instructions,
    decimal? PassThresholdPercent,
    int? MaxAttempts,
    int? HintsAllowed,
    int? EstimatedMinutes,
    int? RequestedItemCount = null);

public sealed record FlashcardInput(
    Guid? KnowledgeNodeId,
    string Front,
    string Back,
    string? Example,
    string? CommonMistake,
    string? Hint,
    string? Keyword = null,
    Guid? SourceCardId = null);

/// <summary>One pair of a matching activity written by the teacher (left term ↔ right short text).</summary>
public sealed record MatchingPairInput(Guid? KnowledgeNodeId, string Left, string Right, Guid? SourceCardId = null);

// ── Teacher suggestion (step "Chọn nội dung" of the wizard) ─────────────────

public sealed record LessonSuggestionDto(
    Guid LessonNodeId,
    string Name,
    string? ChapterName,
    decimal? Percent,
    int QuestionCount,
    decimal? RecognizePercent,
    decimal? UnderstandPercent,
    decimal? ApplyPercent,
    string Strategy,
    string StrategyLabel,
    string Reason,
    Guid? TextbookSeriesId = null);

/// <param name="SubjectId">Class subject; with <paramref name="GradeLevel"/> it loads the curriculum tree (/api/curriculum/*).</param>
public sealed record LearningPathSuggestionDto(
    Guid StudentId,
    Guid SubjectId,
    string GradeLevel,
    string LearnerTier,
    string LearnerTierLabel,
    decimal? AverageScoreOn10,
    int GradedAssignmentCount,
    IReadOnlyList<LessonSuggestionDto> Lessons);

// ── Path ────────────────────────────────────────────────────────────────────

public sealed record LearningPathSummaryDto(
    Guid LearningPathId,
    Guid ClassId,
    Guid StudentId,
    string Title,
    string Status,
    string Goal,
    string LearnerTier,
    string LearnerTierLabel,
    DateOnly StartDate,
    DateOnly? EndDate,
    int Weeks,
    IReadOnlyList<int> Weekdays,
    int SessionMinutes,
    int CompletedActivities,
    int TotalActivities,
    decimal ProgressPercent,
    int EarnedXp,
    bool AiEnriched,
    bool HasPreTest,
    DateTime CreatedAt,
    DateTime? PublishedAt,
    bool AdvancedTests = false);

public sealed record LearningActivityDto(
    Guid ActivityId,
    int OrderIndex,
    string Kind,
    string Title,
    string? Instructions,
    string? TargetLevel,
    int EstimatedMinutes,
    int RequestedItemCount,
    int MissingItemCount,
    decimal PassThresholdPercent,
    int MaxAttempts,
    int HintsAllowed,
    bool CanTestOut,
    int XpReward,
    string ContentSource,
    string Status,
    int AttemptCount,
    decimal? BestScorePercent,
    decimal? LastScorePercent,
    bool? Passed,
    DateTime? CompletedAt,
    object Content,
    bool IsChallenge = false);

public sealed record LearningSessionDto(
    Guid SessionId,
    int OrderIndex,
    int WeekIndex,
    DateOnly ScheduledDate,
    int Minutes,
    string Title,
    string? Goal,
    IReadOnlyList<LearningActivityDto> Activities);

public sealed record LearningStageDto(
    Guid StageId,
    int OrderIndex,
    Guid? CurriculumNodeId,
    string Title,
    string? ChapterName,
    string Strategy,
    string StrategyLabel,
    decimal? BaselinePercent,
    int BaselineQuestionCount,
    string? StrategyReason,
    decimal? PreTestPercent,
    int PreTestQuestionCount,
    bool AdjustedByPreTest,
    int RemedialCount,
    IReadOnlyList<LearningSessionDto> Sessions);

public sealed record LearningPathDetailDto(
    LearningPathSummaryDto Summary,
    string? Description,
    string? Rationale,
    IReadOnlyList<LearningStageDto> Stages);

// ── Student runtime ─────────────────────────────────────────────────────────

public sealed record SubmitActivityItemResultDto(Guid ItemId, bool Correct, decimal Earned);

public sealed record SubmitActivityResultDto(
    Guid ActivityId,
    decimal ScorePercent,
    bool? Passed,
    string Status,
    int AttemptCount,
    int AttemptsLeft,
    IReadOnlyList<SubmitActivityItemResultDto> Items,
    Guid? NextActivityId,
    string PathStatus,
    object? RevealedContent,
    IReadOnlyList<string> PlanChanges,
    bool IsPractice = false);

public sealed record FlashcardReviewItemDto(
    Guid CardId,
    Guid ActivityId,
    Guid? KnowledgeNodeId,
    string Front,
    string Back,
    string? Example,
    string? CommonMistake,
    string? Hint,
    int Box,
    DateOnly DueDate,
    int ReviewCount);

public sealed record FlashcardReviewQueueDto(
    Guid LearningPathId,
    DateOnly Today,
    int DueCount,
    int TotalCards,
    IReadOnlyDictionary<int, int> CardsPerBox,
    IReadOnlyList<FlashcardReviewItemDto> Due);

public sealed record FlashcardReviewResultDto(Guid CardId, int Box, DateOnly DueDate, int ReviewCount, int RemainingDue);

/// <summary>Result of an AI top-up call (hints or questions).</summary>
public sealed record LearningPathAiFillResultDto(
    int ActivitiesUpdated,
    int ItemsAdded,
    int ItemsRejected,
    LearningPathDetailDto Path);

// ── Question bank (teacher picks / auto-fill) ───────────────────────────────

public sealed record BankOptionDto(Guid Id, string Content, bool IsCorrect);

/// <summary>A tagged bank question that fits an activity (same lesson knowledge), with why it may be a poor pick.</summary>
public sealed record BankQuestionPickDto(
    Guid BankQuestionId,
    Guid KnowledgeNodeId,
    string? KnowledgeName,
    string Level,
    string Type,
    string Content,
    IReadOnlyList<BankOptionDto> Options,
    bool InActivity,
    bool UsedElsewhereInPath,
    bool SeenByStudent,
    bool IsShared = false);

/// <param name="Wanted">Questions per level the activity should hold (planned blueprint scaled to its size).</param>
/// <param name="Current">Questions per level it holds now.</param>
public sealed record ActivityBankDto(
    Guid ActivityId,
    int RequestedItemCount,
    int MissingItemCount,
    IReadOnlyDictionary<string, int> Wanted,
    IReadOnlyDictionary<string, int> Current,
    IReadOnlyList<BankQuestionPickDto> Questions);

public sealed record BankFillResultDto(
    int ActivitiesUpdated,
    int ItemsAdded,
    int StillMissing,
    LearningPathDetailDto Path);

// ── Publish ─────────────────────────────────────────────────────────────────

/// <summary>What publishing did on top of going live.</summary>
/// <param name="CardActivitiesRefreshed">Flashcard / matching activities rebuilt from approved knowledge cards.</param>
/// <param name="QuestionsFromBank">Missing question slots filled from the bank.</param>
/// <param name="QuestionsFromAi">Missing question slots filled by the verified AI pipeline.</param>
/// <param name="AiNote">Why AI could not (fully) fill the gaps, when that happened.</param>
/// <param name="Warnings">Activities that went out with fewer questions than planned.</param>
/// <param name="DroppedActivities">Titles of activities removed because they had no content at all.</param>
public sealed record LearningPathPublishResultDto(
    LearningPathDetailDto Path,
    int CardActivitiesRefreshed,
    int QuestionsFromBank,
    int QuestionsFromAi,
    string? AiNote,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<string> DroppedActivities);

public sealed record KnowledgeCardRefreshResultDto(int ActivitiesUpdated, LearningPathDetailDto Path);

// ── Knowledge cards ─────────────────────────────────────────────────────────

/// <summary>Create / update a knowledge card. Null optional texts are cleared.</summary>
public sealed record KnowledgeCardInput(
    Guid KnowledgeNodeId,
    string Term,
    string Definition,
    string? MatchText,
    string? BlankKeyword,
    string? Example,
    string? CommonMistake,
    string? Hint,
    bool IsApproved);

public sealed record KnowledgeCardDto(
    Guid CardId,
    Guid KnowledgeNodeId,
    string Term,
    string Definition,
    string? MatchText,
    string? BlankKeyword,
    string? Example,
    string? CommonMistake,
    string? Hint,
    string Source,
    bool IsApproved,
    DateTime CreatedAt,
    DateTime? UpdatedAt,
    bool IsShared = false);

public sealed record KnowledgeCardNodeDto(
    Guid KnowledgeNodeId,
    string Name,
    string? Requirement,
    IReadOnlyList<KnowledgeCardDto> Cards);

/// <summary>Every knowledge node of a lesson with the teacher's cards on it.</summary>
public sealed record KnowledgeCardLessonDto(
    Guid LessonNodeId,
    string LessonName,
    string? ChapterName,
    IReadOnlyList<KnowledgeCardNodeDto> Knowledge);

public sealed record KnowledgeCardDraftResultDto(int Created, KnowledgeCardLessonDto Lesson);

// ── Report ──────────────────────────────────────────────────────────────────

public sealed record StageImprovementDto(
    Guid StageId,
    string Title,
    string Strategy,
    decimal? BaselinePercent,
    int BaselineQuestionCount,
    decimal? PreTestPercent,
    int PreTestQuestionCount,
    decimal? CheckpointBestPercent,
    decimal? FinalTestPercent,
    int FinalTestQuestionCount,
    decimal? DeltaFromBaseline,
    decimal? DeltaFromPreTest,
    bool AdjustedByPreTest,
    int RemedialCount);

public sealed record LearningPathReportDto(
    Guid LearningPathId,
    string Status,
    decimal ProgressPercent,
    decimal? PreTestPercent,
    decimal? FinalTestPercent,
    decimal? DeltaFromPreTest,
    bool ComparableDifficulty,
    string Note,
    IReadOnlyList<StageImprovementDto> Stages);

/// <summary>Class and student names for the teacher's path list (one lookup for the whole page).</summary>
public sealed record LearningPathDisplayNames(
    IReadOnlyDictionary<Guid, string> ClassNames,
    IReadOnlyDictionary<Guid, (string FullName, string? AvatarUrl)> Students);

/// <summary>
/// One row of the teacher's "Quản lý lộ trình" page: the summary plus where the student is now and whether they
/// fell behind the schedule.
/// </summary>
public sealed record LearningPathTrackingDto(
    LearningPathSummaryDto Summary,
    string ClassName,
    string StudentName,
    string? StudentAvatarUrl,
    int CompletedStages,
    int TotalStages,
    string? CurrentStageTitle,
    Guid? CurrentActivityId,
    string? CurrentActivityTitle,
    string? CurrentActivityKind,
    DateOnly? CurrentSessionDate,
    /// <summary>Activities of sessions scheduled up to today (what the student should have finished by now).</summary>
    int ExpectedActivities,
    /// <summary>ExpectedActivities − finished, never negative. Always 0 for drafts and finished paths.</summary>
    int BehindActivities,
    int FailedCheckpoints,
    /// <summary>Mean best score of attempted graded activities; null when nothing was attempted.</summary>
    decimal? AverageScorePercent,
    DateTime? LastActivityAt,
    bool NeedsAttention);

// ── Templates ("Kho lộ trình mẫu") ──────────────────────────────────────────

public sealed record LearningPathTemplateDto(
    Guid TemplateId,
    Guid SubjectId,
    string Name,
    string? Description,
    string Goal,
    int Weeks,
    IReadOnlyList<int> Weekdays,
    int SessionMinutes,
    bool HasPreTest,
    bool AdvancedTests,
    int StageCount,
    int SessionCount,
    int ActivityCount,
    IReadOnlyList<string> StageTitles,
    Guid? SourceLearningPathId,
    DateTime CreatedAt,
    string GradeLevel = "");

/// <param name="Name">Defaults to the path title.</param>
public sealed record SaveLearningPathTemplateInput(string? Name, string? Description);

/// <param name="Weekdays">Null / empty = the weekdays the template was saved with.</param>
public sealed record ApplyLearningPathTemplateInput(
    DateOnly StartDate,
    IReadOnlyList<int>? Weekdays,
    string? Title);

namespace TuteClass.Application.Services.Analytics.Models;

public sealed record StudentAssessmentSummaryItemDto(
    Guid StudentId,
    decimal? AverageScore,
    string? GradeBand,
    string? Trend,
    bool NeedsAttention,
    bool InsufficientData,
    int GradedAssignmentCount);

public sealed record StudentAssessmentSummaryDto(
    Guid ClassId,
    Guid SubjectId,
    string SubjectName,
    IReadOnlyList<StudentAssessmentSummaryItemDto> Students);

public sealed record MasteryGroupDto(
    string Key,
    string Name,
    string? ParentKey,
    decimal? GradedRatioPercent,
    decimal? AllRatioPercent,
    int GradedCount,
    int TotalCount,
    int BlankCount,
    string Label,
    bool SufficientData);

public sealed record ScoreSeriesPointDto(
    Guid AssignmentId,
    string Title,
    DateTime SubmittedAt,
    decimal ScoreOn10,
    decimal ScorePercent);

public sealed record StrengthWeaknessDto(
    string Text,
    string Kind,
    string Label,
    decimal? RatioPercent,
    int QuestionCount);

public sealed record PaceDto(
    Guid AssignmentId,
    decimal? TimeRatio,
    decimal ScorePercent,
    string? Style);

public sealed record TrendDto(
    string Key,
    string Name,
    decimal? PreviousPercent,
    decimal? RecentPercent,
    decimal? Delta,
    string ScoreLabel,
    bool ComparableDifficulty,
    string? AbilityLabel,
    bool SufficientData);

public sealed record ReviewItemDto(
    string Text,
    string Kind,
    decimal? RatioPercent,
    int QuestionCount);

public sealed record SavedCommentDto(
    string InputHash,
    DateTime GeneratedAt,
    object Output);

public sealed record StudentAssessmentProfileDto(
    Guid ClassId,
    Guid StudentId,
    Guid SubjectId,
    string SubjectName,
    int GradedAssignmentCount,
    decimal? AverageScore,
    string? GradeBand,
    bool NeedsAttention,
    bool InsufficientData,
    string? Trend,
    IReadOnlyList<StrengthWeaknessDto> Strengths,
    IReadOnlyList<StrengthWeaknessDto> Weaknesses,
    IReadOnlyList<ScoreSeriesPointDto> ScoreSeries,
    IReadOnlyList<MasteryGroupDto> Knowledge,
    IReadOnlyList<MasteryGroupDto> Lessons,
    IReadOnlyList<MasteryGroupDto> Chapters,
    IReadOnlyList<MasteryGroupDto> Cognitive,
    IReadOnlyList<PaceDto> RecentPace,
    TrendDto? SubjectTrend,
    IReadOnlyList<TrendDto> ChapterTrends,
    IReadOnlyList<ReviewItemDto> ReviewList,
    bool AvoidingApply,
    string? DominantFirstErrorKind,
    IReadOnlyList<string> TopFirstErrorSteps,
    object AiInput,
    string AiInputHash,
    SavedCommentDto? SavedComment);

public sealed record AssignmentBreakdownDto(
    Guid AssignmentId,
    string Title,
    DateTime SubmittedAt,
    decimal ScoreOn10,
    decimal ScorePercent,
    decimal? PreviousScoreOn10,
    decimal? ScoreDeltaOn10,
    string? ScoreTrendLabel,
    IReadOnlyList<MasteryGroupDto> KnowledgeGood,
    IReadOnlyList<MasteryGroupDto> KnowledgeWeak,
    IReadOnlyList<MasteryGroupDto> Cognitive);

public sealed record GenerateAssessmentCommentResultDto(
    bool Generated,
    bool ReusedExisting,
    string InputHash,
    DateTime GeneratedAt,
    object Output);

/// <summary>Input of the learning-path planner: profile + flat per-question rows.</summary>
public sealed record LearningSignalSnapshot(
    TuteClass.Application.Services.Assignments.Helpers.StudentAssessmentProfile Profile,
    IReadOnlyList<TuteClass.Application.Services.Assignments.Helpers.AssessmentQuestionInput> Questions);

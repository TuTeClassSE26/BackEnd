using System.Text.Json.Serialization;

namespace TuteClass.Application.Services.Analytics.Models;

// ── Tier 1: Normalization & Ingestion Contracts ───────────────────────────

public enum AnswerStatus
{
    ANSWERED_GRADED,
    BLANK,
    UNANSWERED_NOT_GRADED,
    PENDING_GRADING,
    INVALID_TAG,
    EXCLUDED
}

public enum GradingStatus
{
    FINAL,
    PENDING,
    UNGRADED
}

public sealed record AssessmentScope(
    Guid ClassId,
    Guid StudentId,
    Guid SubjectId,
    DateTime? FromUtc,
    DateTime? ToUtcExclusive,
    string SchemaVersion = "1.0");

public sealed record AssessmentDataQuality(
    int TotalQuestions,
    int EligibleForMastery,
    int EligibleForCognitive,
    int BlankCount,
    int PendingCount,
    int InvalidTagCount,
    int ExcludedCount,
    double TagCoverageRate,
    double StepCoverageRate,
    IReadOnlyList<string> QualityWarnings);

public sealed record AssessmentProvenance(
    IReadOnlyList<Guid> AttemptIds,
    IReadOnlyList<Guid> AssignmentIds,
    IReadOnlyList<Guid> SessionIds,
    string PolicyVersion = "1.0");

public sealed record CurriculumRef(
    Guid? KnowledgeId,
    string? KnowledgeKey,
    string? KnowledgeName,
    Guid? LessonId,
    string? LessonKey,
    string? LessonName,
    Guid? ChapterId,
    string? ChapterKey,
    string? ChapterName,
    bool TagConfirmed);

public sealed record NormalizedQuestionResult(
    Guid QuestionId,
    Guid AttemptId,
    Guid AssignmentId,
    AnswerStatus AnswerStatus,
    GradingStatus GradingStatus,
    decimal EarnedScore,
    decimal PossibleScore,
    CurriculumRef? CurriculumRef,
    string? CognitiveLevelRaw,
    bool CognitiveLevelValid,
    DateTime? SubmittedAt,
    string? EvidenceId);

public sealed record EssayStepSignal(
    Guid AttemptId,
    Guid AssignmentId,
    string StepName,
    string? AiSuggestedErrorKind,
    bool IsVerified,
    string VerificationStatus,
    string? ErrorId = null,
    string? Category = null,
    string? ErrorCode = null,
    string? RootErrorId = null);

public sealed record NormalizedAttendance(
    Guid SessionId,
    DateTime SessionDate,
    bool IsPresent,
    bool IsEligible);

public sealed record AssignmentRuntimeMeta(
    Guid AssignmentId,
    string Title,
    DateTime? StartedAt,
    DateTime? SubmittedAt,
    int? DurationMinutes);

public sealed record UnifiedAssessmentDataset(
    AssessmentScope Scope,
    IReadOnlyList<NormalizedQuestionResult> QuestionResults,
    IReadOnlyList<EssayStepSignal> EssayStepSignals,
    IReadOnlyList<NormalizedAttendance> Attendance,
    AssessmentDataQuality DataQuality,
    AssessmentProvenance Provenance,
    IReadOnlyList<AssignmentRuntimeMeta> AssignmentMetas);

// ── Tier 2: Analytical Processing Contracts ───────────────────────────────

public sealed record MasteryMetric(
    string NodeKey,
    string NodeType,
    string DisplayName,
    decimal EarnedScore,
    decimal PossibleScore,
    double AchievementRate,
    int QuestionCount,
    int AssignmentCount,
    IReadOnlyList<string> EvidenceRefs);

public enum ComparabilityStatus
{
    STRUCTURALLY_COMPARABLE,
    NOT_COMPARABLE,
    UNKNOWN
}

public sealed record TrendWindow(
    IReadOnlyList<decimal> PeriodA,
    IReadOnlyList<decimal> PeriodB,
    decimal? AverageA,
    decimal? AverageB,
    decimal? DeltaPercent,
    ComparabilityStatus ComparabilityStatus,
    string ComparabilityReason);

public sealed record CognitiveBucketMetric(
    string Bucket,
    decimal EarnedScore,
    decimal PossibleScore,
    double AchievementRate,
    int QuestionCount,
    IReadOnlyList<string> EvidenceRefs);

public sealed record CompletionMetric(
    int GradedAssignmentCount,
    int TotalEligibleAssignments,
    int BlankQuestionCount,
    int TotalQuestionCount,
    double CompletionRate);

public sealed record AttendanceMetric(
    int PresentCount,
    int EligibleSessionCount,
    double AttendanceRate,
    bool IsAttendanceConcern);

public sealed record PaceRecord(
    Guid AssignmentId,
    decimal? TimeRatio,
    decimal ScorePercent,
    string PaceLabel);

public sealed record ErrorSignalSummary(
    int TotalObservedSignals,
    int VerifiedErrorCount,
    IReadOnlyList<string> TopObservedErrorKinds,
    IReadOnlyList<string> VerifiedErrorKinds,
    bool HasSufficientEvidence,
    IReadOnlyList<string>? VerifiedErrorCodes = null);

public sealed record StudentAnalyticalProfile(
    AssessmentScope Scope,
    decimal? AverageScoreOn10,
    string? GradeBand,
    IReadOnlyList<MasteryMetric> KnowledgeMetrics,
    IReadOnlyList<MasteryMetric> LessonMetrics,
    IReadOnlyList<MasteryMetric> ChapterMetrics,
    IReadOnlyList<CognitiveBucketMetric> CognitiveMetrics,
    bool IsAvoidingApply,
    TrendWindow? SubjectTrend,
    CompletionMetric Completion,
    IReadOnlyList<PaceRecord> RecentPace,
    ErrorSignalSummary ErrorSignals,
    AttendanceMetric Attendance,
    IReadOnlyList<ScoreSeriesPointRecord> ScoreSeries);

public sealed record ScoreSeriesPointRecord(
    Guid AssignmentId,
    string Title,
    DateTime SubmittedAt,
    decimal ScoreOn10);

// ── Tier 3: Assessment Contracts ──────────────────────────────────────────

public enum AssessmentDimension
{
    KNOWLEDGE,
    COGNITIVE,
    PERFORMANCE,
    TREND,
    ERROR,
    PACE,
    ATTENDANCE,
    COMPLETION
}

public enum AssessmentStatus
{
    EVALUATED,
    INSUFFICIENT_DATA,
    NOT_APPLICABLE,
    INVALID_SOURCE
}

public enum MasteryLabel
{
    GOOD,
    PARTIAL,
    NEEDS_IMPROVEMENT
}

public enum AssessmentTrendStatus
{
    UP,
    DOWN,
    STABLE,
    INSUFFICIENT_DATA
}

public sealed record AssessmentItem(
    string AssessmentId,
    AssessmentDimension Dimension,
    string TargetRef,
    AssessmentStatus Status,
    MasteryLabel? MasteryLabel,
    AssessmentTrendStatus? TrendStatus,
    ComparabilityStatus? ComparabilityStatus,
    double? AchievementRate,
    int? QuestionCount,
    string? DisplayLabel,
    IReadOnlyList<string> EvidenceRefs,
    IReadOnlyList<string> ReasonCodes,
    IReadOnlyList<string> Limitations);

public sealed record HighlightItem(
    string AssessmentRef,
    string Kind,
    int PriorityRank,
    IReadOnlyList<string> ReasonCodes);

public sealed record ReviewPriorityItem(
    string TargetRef,
    IReadOnlyList<string> SourceAssessmentRefs,
    int PriorityRank,
    string ReasonCode);

public sealed record StudentAssessmentProfileV2(
    AssessmentScope Scope,
    bool NeedsAttention,
    IReadOnlyList<string> NeedsAttentionReasons,
    bool InsufficientData,
    IReadOnlyList<AssessmentItem> FullAssessment,
    IReadOnlyList<HighlightItem> Strengths,
    IReadOnlyList<HighlightItem> Weaknesses,
    IReadOnlyList<ReviewPriorityItem> ReviewPriorities,
    string PolicyVersion);

// ── Tier 4: Scoped AI Insight Contracts ───────────────────────────────────

public enum AIInsightScope
{
    OVERVIEW = 0,
    KNOWLEDGE = 1,
    // 2 COGNITIVE, 3 ASSIGNMENT, 4 ERROR_PATTERN removed — keep HIGHLIGHTS wire value stable
    HIGHLIGHTS = 5
}

public enum AIInsightStatus
{
    NOT_GENERATED,
    GENERATING,
    READY,
    STALE,
    FAILED,
    INSUFFICIENT_DATA,
    SAFE_FALLBACK,
    /// <summary>Legacy wire value from older AI payloads; prefer <see cref="INSUFFICIENT_DATA"/>.</summary>
    INSUFFICIENT_EVIDENCE
}

public sealed record AIInsightContext(
    string Scope,
    string? TargetRef,
    Guid ClassId,
    Guid StudentId,
    Guid SubjectId,
    string? SubjectName,
    DateTime? FromUtc,
    DateTime? ToUtcExclusive,
    string Locale,
    string PolicyVersion);

public sealed record AIEvidenceItem(
    string EvidenceId,
    string Type,
    string Summary,
    decimal? EarnedScore = null,
    decimal? PossibleScore = null,
    double? AchievementRate = null,
    int? QuestionCount = null,
    int? AssignmentCount = null,
    IReadOnlyList<string>? SourceRefs = null);

public sealed record AIAssessmentRef(
    string AssessmentId,
    string DisplayLabel,
    double? AchievementRate,
    string? StatusLabel,
    string Dimension,
    string Status,
    string? Label,
    IReadOnlyList<string> ReasonCodes,
    IReadOnlyList<string> Limitations,
    IReadOnlyList<string> EvidenceIds);

/// <summary>UI highlight card row projected for OVERVIEW paraphrase (matches FE cards).</summary>
public sealed record UiHighlightRef(
    string AssessmentId,
    string TargetRef,
    string DisplayName,
    string Dimension);

public sealed record AIInsightConstraints(
    IReadOnlyList<string> AllowedAssessmentRefs,
    IReadOnlyList<string> AllowedRecommendationTargets,
    IReadOnlyList<string> AllowedEvidenceIds,
    IReadOnlyList<string> ForbiddenClaims,
    IReadOnlyList<UiHighlightRef>? UiStrengths = null,
    IReadOnlyList<UiHighlightRef>? UiWeaknesses = null);

public sealed record ScopedInsightRequest(
    AIInsightScope Scope,
    string? TargetRef,
    string SchemaVersion,
    string PolicyVersion,
    string GenerationConfigVersion,
    AIInsightContext Context,
    IReadOnlyList<AIAssessmentRef> Assessments,
    IReadOnlyList<AIEvidenceItem> Evidence,
    AIInsightConstraints Constraints,
    string StudentPronoun = "em");

public sealed record AIInsightRecommendation(
    string TargetRef,
    string Text);

public sealed record AIInsightItem(
    string InsightId,
    string? AssessmentRef,
    string Type,
    string Interpretation,
    string? Explanation,
    IReadOnlyList<string> EvidenceIds,
    AIInsightRecommendation? Recommendation,
    IReadOnlyList<string> Limitations,
    string? StrengthNarrative = null,
    string? WeaknessNarrative = null);

public sealed record StructuredAIInsightsResult(
    AIInsightScope Scope,
    string? TargetRef,
    AIInsightStatus Status,
    string InputHash,
    DateTime? GeneratedAt,
    string SchemaVersion,
    string PolicyVersion,
    string GenerationConfigVersion,
    IReadOnlyList<AIInsightItem> Insights,
    string? FallbackReason);

public sealed record GenerateInsightsRequestDto(
    string Scope,
    string? TargetRef,
    string? From,
    string? To);

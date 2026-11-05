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
    Guid? LessonId,
    string? LessonKey,
    Guid? ChapterId,
    string? ChapterKey,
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
    string VerificationStatus);

public sealed record NormalizedAttendance(
    Guid SessionId,
    DateTime SessionDate,
    bool IsPresent,
    bool IsEligible);

public sealed record UnifiedAssessmentDataset(
    AssessmentScope Scope,
    IReadOnlyList<NormalizedQuestionResult> QuestionResults,
    IReadOnlyList<EssayStepSignal> EssayStepSignals,
    IReadOnlyList<NormalizedAttendance> Attendance,
    AssessmentDataQuality DataQuality,
    AssessmentProvenance Provenance);

// ── Tier 2: Analytical Processing Contracts ───────────────────────────────

public sealed record MasteryMetric(
    string NodeKey,
    string NodeType,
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
    bool HasSufficientEvidence);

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
    OVERVIEW,
    KNOWLEDGE,
    COGNITIVE,
    ASSIGNMENT,
    ERROR_PATTERN
}

public enum AIInsightStatus
{
    NOT_GENERATED,
    GENERATING,
    READY,
    STALE,
    FAILED,
    INSUFFICIENT_EVIDENCE
}

public sealed record AIEvidenceItem(
    string EvidenceId,
    string Type,
    string Summary);

public sealed record AIAssessmentRef(
    string AssessmentId,
    string DisplayLabel,
    double? AchievementRate,
    string? StatusLabel);

public sealed record AIInsightConstraints(
    IReadOnlyList<string> AllowedAssessmentRefs,
    IReadOnlyList<string> AllowedRecommendationTargets,
    IReadOnlyList<string> AllowedEvidenceIds,
    IReadOnlyList<string> ForbiddenClaims);

public sealed record ScopedInsightRequest(
    AIInsightScope Scope,
    string? TargetRef,
    string SchemaVersion,
    string PolicyVersion,
    string GenerationConfigVersion,
    IReadOnlyList<AIAssessmentRef> Assessments,
    IReadOnlyList<AIEvidenceItem> Evidence,
    AIInsightConstraints Constraints,
    string StudentPronoun = "em");

public sealed record AIInsightItem(
    string InsightId,
    string? AssessmentRef,
    string Type,
    string Interpretation,
    string? Explanation,
    IReadOnlyList<string> EvidenceIds,
    string? Recommendation);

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

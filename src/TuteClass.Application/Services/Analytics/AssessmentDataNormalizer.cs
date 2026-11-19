using TuteClass.Application.Services.Analytics.Models;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Analytics;

public sealed record RawAttemptData(
    Guid AttemptId,
    Guid AssignmentId,
    string Title,
    bool IsGraded,
    DateTime? SubmittedAt,
    DateTime? StartedAt,
    int? DurationMinutes,
    IReadOnlyList<RawQuestionData> Questions);

public sealed record RawQuestionData(
    Guid QuestionId,
    bool HasAnswer,
    decimal? EarnedScore,
    decimal PossibleScore,
    string GradingStatus,
    bool IsExcluded,
    Guid? KnowledgeNodeId,
    bool TagConfirmed,
    string? CognitiveLevelRaw,
    IReadOnlyList<RawEssayStep> EssaySteps);

public sealed record RawEssayStep(
    string StepName,
    string? AiSuggestedErrorKind,
    bool IsVerified,
    string? ErrorId = null,
    string? Category = null,
    string? ErrorCode = null,
    string? VerificationStatus = null,
    string? RootErrorId = null);

public sealed record RawSessionData(
    Guid SessionId,
    DateTime SessionDate,
    bool IsPresent,
    string Status);

public sealed record RawCurriculumNode(
    Guid NodeId,
    string Key,
    string Name,
    Guid? ParentId,
    string NodeType);

/// <summary>
/// Tier 1: Normalizes raw DB entities into a unified, versioned assessment dataset.
/// Policy: latest graded attempt per assignment. No null→0 coercion for mastery.
/// </summary>
public sealed class AssessmentDataNormalizer
{
    private const string PolicyVersion = "1.0";

    public UnifiedAssessmentDataset Normalize(
        AssessmentScope scope,
        IReadOnlyList<RawAttemptData> attempts,
        IReadOnlyList<RawSessionData> sessions,
        IReadOnlyDictionary<Guid, RawCurriculumNode> curriculumNodes)
    {
        var warnings = new List<string>();
        var questionResults = new List<NormalizedQuestionResult>();
        var essaySignals = new List<EssayStepSignal>();
        var attemptIds = new HashSet<Guid>();
        var assignmentIds = new HashSet<Guid>();

        var latestAttemptPerAssignment = SelectLatestGradedAttempts(attempts);

        foreach (var attempt in latestAttemptPerAssignment)
        {
            attemptIds.Add(attempt.AttemptId);
            assignmentIds.Add(attempt.AssignmentId);

            foreach (var q in attempt.Questions)
            {
                var curriculumRef = ResolveCurriculumRef(q, curriculumNodes, warnings);
                var answerStatus = ClassifyAnswerStatus(q);
                var gradingStatus = ClassifyGradingStatus(q);
                var evidenceId = $"Q:{q.QuestionId}:A:{attempt.AttemptId}";

                var cognitiveLevelValid = Enum.TryParse<CognitiveLevel>(q.CognitiveLevelRaw, true, out _)
                    && q.CognitiveLevelRaw is not null;

                questionResults.Add(new NormalizedQuestionResult(
                    QuestionId: q.QuestionId,
                    AttemptId: attempt.AttemptId,
                    AssignmentId: attempt.AssignmentId,
                    AnswerStatus: answerStatus,
                    GradingStatus: gradingStatus,
                    EarnedScore: gradingStatus == GradingStatus.FINAL ? (q.EarnedScore ?? 0m) : 0m,
                    PossibleScore: q.PossibleScore,
                    CurriculumRef: curriculumRef,
                    CognitiveLevelRaw: q.CognitiveLevelRaw,
                    CognitiveLevelValid: cognitiveLevelValid,
                    SubmittedAt: attempt.SubmittedAt,
                    EvidenceId: evidenceId));

                foreach (var step in q.EssaySteps)
                {
                    var verificationStatus = !string.IsNullOrWhiteSpace(step.VerificationStatus)
                        ? step.VerificationStatus!
                        : step.IsVerified
                            ? "VERIFIED"
                            : step.AiSuggestedErrorKind != null ? "AI_SUGGESTED" : "UNKNOWN";
                    essaySignals.Add(new EssayStepSignal(
                        AttemptId: attempt.AttemptId,
                        AssignmentId: attempt.AssignmentId,
                        StepName: step.StepName,
                        AiSuggestedErrorKind: step.Category ?? step.AiSuggestedErrorKind,
                        IsVerified: step.IsVerified,
                        VerificationStatus: verificationStatus,
                        ErrorId: step.ErrorId,
                        Category: step.Category,
                        ErrorCode: step.ErrorCode,
                        RootErrorId: step.RootErrorId));
                }
            }
        }

        var normalizedAttendance = sessions
            .Select(s => new NormalizedAttendance(
                SessionId: s.SessionId,
                SessionDate: s.SessionDate,
                IsPresent: s.IsPresent,
                IsEligible: !string.Equals(s.Status, "Cancelled", StringComparison.OrdinalIgnoreCase)))
            .ToList();

        var dataQuality = ComputeDataQuality(questionResults, essaySignals, warnings);
        var provenance = new AssessmentProvenance(
            AttemptIds: [..attemptIds],
            AssignmentIds: [..assignmentIds],
            SessionIds: sessions.Select(s => s.SessionId).ToList(),
            PolicyVersion: PolicyVersion);

        var assignmentMetas = latestAttemptPerAssignment
            .Select(a => new AssignmentRuntimeMeta(
                a.AssignmentId,
                a.Title,
                a.StartedAt,
                a.SubmittedAt,
                a.DurationMinutes))
            .ToList();

        return new UnifiedAssessmentDataset(
            Scope: scope,
            QuestionResults: questionResults,
            EssayStepSignals: essaySignals,
            Attendance: normalizedAttendance,
            DataQuality: dataQuality,
            Provenance: provenance,
            AssignmentMetas: assignmentMetas);
    }

    private static IReadOnlyList<RawAttemptData> SelectLatestGradedAttempts(
        IReadOnlyList<RawAttemptData> attempts)
    {
        return attempts
            .GroupBy(a => a.AssignmentId)
            .Select(g =>
                g.Where(a => a.IsGraded)
                 .OrderByDescending(a => a.SubmittedAt)
                 .FirstOrDefault()
                ?? g.OrderByDescending(a => a.SubmittedAt).First())
            .ToList();
    }

    private static AnswerStatus ClassifyAnswerStatus(RawQuestionData q)
    {
        if (q.IsExcluded) return AnswerStatus.EXCLUDED;
        if (!q.HasAnswer && q.GradingStatus is "PENDING" or "Pending") return AnswerStatus.PENDING_GRADING;
        if (!q.HasAnswer) return AnswerStatus.BLANK;
        if (q.EarnedScore is null) return AnswerStatus.UNANSWERED_NOT_GRADED;
        return AnswerStatus.ANSWERED_GRADED;
    }

    private static GradingStatus ClassifyGradingStatus(RawQuestionData q)
    {
        return q.GradingStatus switch
        {
            "FINAL" or "Graded" => GradingStatus.FINAL,
            "PENDING" or "Pending" => GradingStatus.PENDING,
            _ => GradingStatus.UNGRADED
        };
    }

    private static CurriculumRef? ResolveCurriculumRef(
        RawQuestionData q,
        IReadOnlyDictionary<Guid, RawCurriculumNode> curriculumNodes,
        List<string> warnings)
    {
        if (q.KnowledgeNodeId is null) return null;

        if (!curriculumNodes.TryGetValue(q.KnowledgeNodeId.Value, out var knowledgeNode))
        {
            warnings.Add($"MISSING_CURRICULUM_NODE:{q.KnowledgeNodeId}");
            return null;
        }

        var lessonNode = knowledgeNode.ParentId.HasValue
            && curriculumNodes.TryGetValue(knowledgeNode.ParentId.Value, out var ln) ? ln : null;
        var chapterNode = lessonNode?.ParentId.HasValue == true
            && curriculumNodes.TryGetValue(lessonNode.ParentId!.Value, out var cn) ? cn : null;

        return new CurriculumRef(
            KnowledgeId: knowledgeNode.NodeId,
            KnowledgeKey: knowledgeNode.Key,
            KnowledgeName: knowledgeNode.Name,
            LessonId: lessonNode?.NodeId,
            LessonKey: lessonNode?.Key,
            LessonName: lessonNode?.Name,
            ChapterId: chapterNode?.NodeId,
            ChapterKey: chapterNode?.Key,
            ChapterName: chapterNode?.Name,
            TagConfirmed: q.TagConfirmed);
    }

    private static AssessmentDataQuality ComputeDataQuality(
        IReadOnlyList<NormalizedQuestionResult> questions,
        IReadOnlyList<EssayStepSignal> essaySignals,
        List<string> warnings)
    {
        var total = questions.Count;
        var eligibleMastery = questions.Count(q =>
            q.AnswerStatus == AnswerStatus.ANSWERED_GRADED
            && q.GradingStatus == GradingStatus.FINAL
            && q.CurriculumRef is { TagConfirmed: true });
        var eligibleCognitive = questions.Count(q =>
            q.AnswerStatus == AnswerStatus.ANSWERED_GRADED
            && q.GradingStatus == GradingStatus.FINAL
            && q.CognitiveLevelValid);
        var blank = questions.Count(q => q.AnswerStatus == AnswerStatus.BLANK);
        var pending = questions.Count(q => q.AnswerStatus == AnswerStatus.PENDING_GRADING);
        var invalidTag = questions.Count(q =>
            q.CurriculumRef is not null && !q.CurriculumRef.TagConfirmed);
        var excluded = questions.Count(q => q.AnswerStatus == AnswerStatus.EXCLUDED);

        var tagCoverage = total == 0 ? 0.0 :
            (double)questions.Count(q => q.CurriculumRef is { TagConfirmed: true }) / total;
        var attemptCount = Math.Max(1, questions.Select(q => q.AttemptId).Distinct().Count());
        var stepCoverage = essaySignals.Count == 0
            ? 0.0
            : Math.Round(
                (double)essaySignals.Select(s => s.AttemptId).Distinct().Count() / attemptCount,
                3);

        return new AssessmentDataQuality(
            TotalQuestions: total,
            EligibleForMastery: eligibleMastery,
            EligibleForCognitive: eligibleCognitive,
            BlankCount: blank,
            PendingCount: pending,
            InvalidTagCount: invalidTag,
            ExcludedCount: excluded,
            TagCoverageRate: Math.Round(tagCoverage, 3),
            StepCoverageRate: stepCoverage,
            QualityWarnings: warnings);
    }
}

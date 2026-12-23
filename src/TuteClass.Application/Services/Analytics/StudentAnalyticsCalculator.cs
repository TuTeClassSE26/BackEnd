using TuteClass.Application.Services.Analytics.Models;
using TuteClass.Application.Services.Assignments.Helpers;

namespace TuteClass.Application.Services.Analytics;

/// <summary>
/// Tier 2: Computes analytical metrics from normalized data.
/// Roll-up = sum earned / sum possible (NOT avg of child rates).
/// </summary>
public sealed class StudentAnalyticsCalculator
{
    private const int MinAssignmentsForTrend = 6;
    private const int TrendWindowSize = 3;
    private const double AttendanceConcernThreshold = 0.8;
    private const double ChapterOverlapThreshold = 0.5;
    private const decimal FastPaceThreshold = 0.6m;

    public StudentAnalyticalProfile Calculate(UnifiedAssessmentDataset dataset)
    {
        var questions = dataset.QuestionResults;
        var scope = dataset.Scope;
        var metas = dataset.AssignmentMetas.ToDictionary(m => m.AssignmentId);

        var scoreSeries = BuildScoreSeries(questions, metas);
        var avgScore = scoreSeries.Count > 0
            ? scoreSeries.Average(s => s.ScoreOn10)
            : (decimal?)null;
        var gradeBand = avgScore.HasValue
            ? StudentAssessmentCalculator.MapGradeBand(avgScore.Value)
            : null;

        var masteryEligible = questions
            .Where(q => q.AnswerStatus == AnswerStatus.ANSWERED_GRADED
                     && q.GradingStatus == GradingStatus.FINAL
                     && q.CurriculumRef is { TagConfirmed: true })
            .ToList();

        var knowledgeMetrics = ComputeKnowledgeRollup(
            masteryEligible,
            "KNOWLEDGE",
            q => q.CurriculumRef!.KnowledgeKey!,
            q => q.CurriculumRef!.KnowledgeName ?? q.CurriculumRef.KnowledgeKey!);
        var lessonMetrics = ComputeKnowledgeRollup(
            masteryEligible,
            "LESSON",
            q => q.CurriculumRef!.LessonKey ?? "UNKNOWN_LESSON",
            q => q.CurriculumRef!.LessonName ?? q.CurriculumRef.LessonKey ?? "Bài");
        var chapterMetrics = ComputeKnowledgeRollup(
            masteryEligible,
            "CHAPTER",
            q => q.CurriculumRef!.ChapterKey ?? "UNKNOWN_CHAPTER",
            q => q.CurriculumRef!.ChapterName ?? q.CurriculumRef.ChapterKey ?? "Chương");

        var cognitiveEligible = questions
            .Where(q => q.AnswerStatus == AnswerStatus.ANSWERED_GRADED
                     && q.GradingStatus == GradingStatus.FINAL
                     && q.CognitiveLevelValid)
            .ToList();
        var cognitiveMetrics = ComputeCognitiveBuckets(cognitiveEligible);
        var isAvoidingApply = IsAvoidingApply(cognitiveEligible);

        var trend = ComputeTrend(scoreSeries, masteryEligible);
        var completion = ComputeCompletion(questions, dataset.Provenance);
        var pace = ComputePace(questions, metas);
        var errorSignals = SummarizeErrorSignals(dataset.EssayStepSignals);
        var attendanceMetric = ComputeAttendance(dataset.Attendance);

        return new StudentAnalyticalProfile(
            Scope: scope,
            AverageScoreOn10: avgScore,
            GradeBand: gradeBand,
            KnowledgeMetrics: knowledgeMetrics,
            LessonMetrics: lessonMetrics,
            ChapterMetrics: chapterMetrics,
            CognitiveMetrics: cognitiveMetrics,
            IsAvoidingApply: isAvoidingApply,
            SubjectTrend: trend,
            Completion: completion,
            RecentPace: pace,
            ErrorSignals: errorSignals,
            Attendance: attendanceMetric,
            ScoreSeries: scoreSeries);
    }

    private static IReadOnlyList<ScoreSeriesPointRecord> BuildScoreSeries(
        IReadOnlyList<NormalizedQuestionResult> questions,
        IReadOnlyDictionary<Guid, AssignmentRuntimeMeta> metas)
    {
        return questions
            .Where(q => q.SubmittedAt.HasValue && q.PossibleScore > 0)
            .GroupBy(q => q.AssignmentId)
            .Select(g =>
            {
                var earned = g.Sum(q => q.GradingStatus == GradingStatus.FINAL ? q.EarnedScore : 0m);
                var possible = g.Sum(q => q.PossibleScore);
                var scoreOn10 = possible > 0
                    ? Math.Round(earned / possible * 10m, 2)
                    : 0m;
                var submittedAt = g.Min(q => q.SubmittedAt!.Value);
                var title = metas.TryGetValue(g.Key, out var meta) ? meta.Title : g.Key.ToString();
                return new ScoreSeriesPointRecord(g.Key, title, submittedAt, scoreOn10);
            })
            .OrderBy(s => s.SubmittedAt)
            .ToList();
    }

    private static List<MasteryMetric> ComputeKnowledgeRollup(
        IReadOnlyList<NormalizedQuestionResult> eligible,
        string nodeType,
        Func<NormalizedQuestionResult, string> keySelector,
        Func<NormalizedQuestionResult, string> nameSelector)
    {
        return eligible
            .GroupBy(keySelector)
            .Where(g => !string.IsNullOrEmpty(g.Key))
            .Select(g =>
            {
                var earned = g.Sum(q => q.EarnedScore);
                var possible = g.Sum(q => q.PossibleScore);
                var rate = possible > 0 ? (double)(earned / possible) : 0.0;
                var assignmentIds = g.Select(q => q.AssignmentId).Distinct().ToHashSet();
                return new MasteryMetric(
                    NodeKey: g.Key,
                    NodeType: nodeType,
                    DisplayName: nameSelector(g.First()),
                    EarnedScore: earned,
                    PossibleScore: possible,
                    AchievementRate: Math.Round(rate, 4),
                    QuestionCount: g.Count(),
                    AssignmentCount: assignmentIds.Count,
                    EvidenceRefs: g.Select(q => q.EvidenceId!).Where(id => id != null).ToList());
            })
            .ToList();
    }

    private static IReadOnlyList<CognitiveBucketMetric> ComputeCognitiveBuckets(
        IReadOnlyList<NormalizedQuestionResult> eligible)
    {
        var buckets = new[] { "Recognize", "Understand", "Apply" };
        return buckets.Select(bucket =>
        {
            var group = eligible
                .Where(q => string.Equals(q.CognitiveLevelRaw, bucket, StringComparison.OrdinalIgnoreCase))
                .ToList();
            var earned = group.Sum(q => q.EarnedScore);
            var possible = group.Sum(q => q.PossibleScore);
            var rate = possible > 0 ? (double)(earned / possible) : 0.0;
            return new CognitiveBucketMetric(
                Bucket: bucket.ToUpperInvariant(),
                EarnedScore: earned,
                PossibleScore: possible,
                AchievementRate: Math.Round(rate, 4),
                QuestionCount: group.Count,
                EvidenceRefs: group.Select(q => q.EvidenceId!).Where(id => id != null).ToList());
        }).ToList();
    }

    private static bool IsAvoidingApply(IReadOnlyList<NormalizedQuestionResult> eligible)
    {
        var applyCount = eligible.Count(q =>
            string.Equals(q.CognitiveLevelRaw, "Apply", StringComparison.OrdinalIgnoreCase));
        var totalCount = eligible.Count;
        return totalCount >= 10 && applyCount < totalCount * 0.05;
    }

    private static TrendWindow? ComputeTrend(
        IReadOnlyList<ScoreSeriesPointRecord> scores,
        IReadOnlyList<NormalizedQuestionResult> masteryEligible)
    {
        if (scores.Count < MinAssignmentsForTrend)
        {
            return null;
        }

        var sorted = scores.OrderBy(s => s.SubmittedAt).ToList();
        var periodA = sorted.Take(TrendWindowSize).ToList();
        var periodB = sorted.TakeLast(TrendWindowSize).ToList();

        var avgA = periodA.Average(s => s.ScoreOn10);
        var avgB = periodB.Average(s => s.ScoreOn10);
        var delta = avgB - avgA;

        var idsA = periodA.Select(s => s.AssignmentId).ToHashSet();
        var idsB = periodB.Select(s => s.AssignmentId).ToHashSet();
        var chaptersA = masteryEligible
            .Where(q => idsA.Contains(q.AssignmentId) && q.CurriculumRef?.ChapterKey is not null)
            .Select(q => q.CurriculumRef!.ChapterKey!)
            .ToHashSet(StringComparer.Ordinal);
        var chaptersB = masteryEligible
            .Where(q => idsB.Contains(q.AssignmentId) && q.CurriculumRef?.ChapterKey is not null)
            .Select(q => q.CurriculumRef!.ChapterKey!)
            .ToHashSet(StringComparer.Ordinal);

        var union = chaptersA.Union(chaptersB, StringComparer.Ordinal).ToList();
        var overlap = chaptersA.Intersect(chaptersB, StringComparer.Ordinal).Count();
        var overlapRate = union.Count == 0 ? 0.0 : (double)overlap / union.Count;
        var comparable = chaptersA.Count > 0
            && chaptersB.Count > 0
            && overlapRate >= ChapterOverlapThreshold;

        return new TrendWindow(
            PeriodA: periodA.Select(s => s.ScoreOn10).ToList(),
            PeriodB: periodB.Select(s => s.ScoreOn10).ToList(),
            AverageA: avgA,
            AverageB: avgB,
            DeltaPercent: delta,
            ComparabilityStatus: comparable
                ? ComparabilityStatus.STRUCTURALLY_COMPARABLE
                : ComparabilityStatus.NOT_COMPARABLE,
            ComparabilityReason: comparable
                ? $"Chapter overlap {overlapRate:P0}"
                : $"Chapter overlap {overlapRate:P0} below threshold");
    }

    private static CompletionMetric ComputeCompletion(
        IReadOnlyList<NormalizedQuestionResult> questions,
        AssessmentProvenance provenance)
    {
        var total = questions.Count;
        var blank = questions.Count(q => q.AnswerStatus == AnswerStatus.BLANK);
        var assignmentCount = provenance.AssignmentIds.Count;
        var gradedAssignments = questions
            .Where(q => q.GradingStatus == GradingStatus.FINAL)
            .Select(q => q.AssignmentId)
            .Distinct()
            .Count();

        return new CompletionMetric(
            GradedAssignmentCount: gradedAssignments,
            TotalEligibleAssignments: assignmentCount,
            BlankQuestionCount: blank,
            TotalQuestionCount: total,
            CompletionRate: total > 0 ? Math.Round(1.0 - (double)blank / total, 3) : 1.0);
    }

    private static IReadOnlyList<PaceRecord> ComputePace(
        IReadOnlyList<NormalizedQuestionResult> questions,
        IReadOnlyDictionary<Guid, AssignmentRuntimeMeta> metas)
    {
        return questions
            .GroupBy(q => q.AssignmentId)
            .Select(g =>
            {
                var earned = g.Sum(q => q.GradingStatus == GradingStatus.FINAL ? q.EarnedScore : 0m);
                var possible = g.Sum(q => q.PossibleScore);
                var scorePercent = possible > 0 ? Math.Round(earned / possible * 100m, 1) : 0m;
                decimal? timeRatio = null;
                var label = "UNKNOWN";
                if (metas.TryGetValue(g.Key, out var meta)
                    && meta.DurationMinutes is > 0
                    && meta.StartedAt.HasValue
                    && meta.SubmittedAt.HasValue)
                {
                    var usedMinutes = (decimal)(meta.SubmittedAt.Value - meta.StartedAt.Value).TotalMinutes;
                    if (usedMinutes < 0)
                    {
                        usedMinutes = 0;
                    }

                    timeRatio = Math.Round(usedMinutes / meta.DurationMinutes.Value, 3);
                    label = timeRatio < FastPaceThreshold ? "FAST" : "NOT_FAST";
                }

                return new PaceRecord(
                    AssignmentId: g.Key,
                    TimeRatio: timeRatio,
                    ScorePercent: scorePercent,
                    PaceLabel: label);
            })
            .ToList();
    }

    private static ErrorSignalSummary SummarizeErrorSignals(IReadOnlyList<EssayStepSignal> signals)
    {
        var total = signals.Count;
        // Prefer per-error taxonomy verificationStatus; IsVerified already set only for TEACHER_* roots.
        var verified = signals
            .Where(s => s.IsVerified
                && (string.IsNullOrWhiteSpace(s.VerificationStatus)
                    || s.VerificationStatus is "TEACHER_VERIFIED" or "TEACHER_CORRECTED" or "VERIFIED"))
            .Where(s => string.IsNullOrWhiteSpace(s.RootErrorId))
            .GroupBy(s => s.ErrorId ?? $"{s.AttemptId}:{s.StepName}:{s.ErrorCode}:{s.Category}")
            .Select(g => g.First())
            .ToList();
        var observed = signals
            .Where(s => s.Category != null || s.AiSuggestedErrorKind != null)
            .GroupBy(s => s.Category ?? s.AiSuggestedErrorKind!)
            .OrderByDescending(g => g.Count())
            .Take(3)
            .Select(g => g.Key)
            .ToList();
        var verifiedKinds = verified
            .GroupBy(s => s.Category ?? s.AiSuggestedErrorKind ?? "UNKNOWN")
            .OrderByDescending(g => g.Count())
            .Select(g => g.Key)
            .ToList();
        var verifiedCodes = verified
            .Where(s => !string.IsNullOrWhiteSpace(s.ErrorCode))
            .GroupBy(s => s.ErrorCode!)
            .OrderByDescending(g => g.Count())
            .Select(g => g.Key)
            .ToList();

        return new ErrorSignalSummary(
            TotalObservedSignals: total,
            VerifiedErrorCount: verified.Count,
            TopObservedErrorKinds: observed,
            VerifiedErrorKinds: verifiedKinds,
            HasSufficientEvidence: verified.Count >= 2,
            VerifiedErrorCodes: verifiedCodes);
    }

    private static AttendanceMetric ComputeAttendance(IReadOnlyList<NormalizedAttendance> attendance)
    {
        var eligible = attendance.Where(a => a.IsEligible).ToList();
        var present = eligible.Count(a => a.IsPresent);
        var rate = eligible.Count > 0 ? (double)present / eligible.Count : 1.0;
        return new AttendanceMetric(
            PresentCount: present,
            EligibleSessionCount: eligible.Count,
            AttendanceRate: Math.Round(rate, 3),
            IsAttendanceConcern: rate < AttendanceConcernThreshold);
    }
}

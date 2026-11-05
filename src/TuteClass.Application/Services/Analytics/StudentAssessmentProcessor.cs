using TuteClass.Application.Services.Analytics.Models;

namespace TuteClass.Application.Services.Analytics;

/// <summary>
/// Tier 3: Evaluates student assessment profile (fullAssessment + highlights + review priorities).
/// </summary>
public sealed class StudentAssessmentProcessor
{
    private const string PolicyVersion = "1.0";
    private const double GoodThreshold = 0.80;
    private const double PartialThreshold = 0.50;
    private const int MinQuestionsForMastery = 3;
    private const int MaxStrengthHighlights = 2;
    private const int MaxWeaknessHighlights = 2;
    private const int MaxReviewPriorities = 3;

    public StudentAssessmentProfileV2 Evaluate(StudentAnalyticalProfile profile)
    {
        var allItems = new List<AssessmentItem>();

        allItems.AddRange(EvaluateKnowledgeNodes(profile.KnowledgeMetrics));
        allItems.AddRange(EvaluateKnowledgeNodes(profile.LessonMetrics));
        allItems.AddRange(EvaluateKnowledgeNodes(profile.ChapterMetrics));
        allItems.AddRange(EvaluateCognitiveBuckets(profile.CognitiveMetrics));

        var trendItem = EvaluateTrend(profile.SubjectTrend, profile.Completion.GradedAssignmentCount);
        if (trendItem != null) allItems.Add(trendItem);

        allItems.Add(EvaluateErrors(profile.ErrorSignals));
        allItems.Add(EvaluateAttendance(profile.Attendance));
        allItems.Add(EvaluateCompletion(profile.Completion));

        var strengths = SelectHighlights(allItems, "STRENGTH", MaxStrengthHighlights);
        var weaknesses = SelectHighlights(allItems, "WEAKNESS", MaxWeaknessHighlights);
        var reviewPriorities = BuildReviewPriorities(allItems, MaxReviewPriorities);

        var needsAttentionReasons = new List<string>();
        if (profile.GradeBand is "Kém" or "Trung bình")
        {
            needsAttentionReasons.Add("LOW_ACADEMIC");
        }
        if (profile.Attendance.IsAttendanceConcern)
        {
            needsAttentionReasons.Add("ATTENDANCE_CONCERN");
        }

        var insufficientData = profile.Completion.GradedAssignmentCount == 0;

        return new StudentAssessmentProfileV2(
            Scope: profile.Scope,
            NeedsAttention: needsAttentionReasons.Count > 0,
            NeedsAttentionReasons: needsAttentionReasons,
            InsufficientData: insufficientData,
            FullAssessment: allItems,
            Strengths: strengths,
            Weaknesses: weaknesses,
            ReviewPriorities: reviewPriorities,
            PolicyVersion: PolicyVersion);
    }

    private static IReadOnlyList<AssessmentItem> EvaluateKnowledgeNodes(IReadOnlyList<MasteryMetric> metrics)
    {
        return metrics.Select(m =>
        {
            AssessmentStatus status;
            MasteryLabel? masteryLabel;
            var limitations = new List<string>();

            if (m.QuestionCount < MinQuestionsForMastery)
            {
                status = AssessmentStatus.INSUFFICIENT_DATA;
                masteryLabel = null;
                limitations.Add("BELOW_MIN_QUESTION_COUNT");
            }
            else
            {
                status = AssessmentStatus.EVALUATED;
                masteryLabel = m.AchievementRate >= GoodThreshold ? MasteryLabel.GOOD
                    : m.AchievementRate >= PartialThreshold ? MasteryLabel.PARTIAL
                    : MasteryLabel.NEEDS_IMPROVEMENT;
            }

            if (m.AssignmentCount == 1) limitations.Add("SINGLE_ASSIGNMENT");

            var displayLabel = masteryLabel switch
            {
                MasteryLabel.GOOD => "Tốt",
                MasteryLabel.PARTIAL => "Một phần",
                MasteryLabel.NEEDS_IMPROVEMENT => "Cần cải thiện",
                _ => "Chưa đủ dữ liệu"
            };

            return new AssessmentItem(
                AssessmentId: $"{m.NodeType}:{m.NodeKey}",
                Dimension: AssessmentDimension.KNOWLEDGE,
                TargetRef: m.NodeKey,
                Status: status,
                MasteryLabel: masteryLabel,
                TrendStatus: null,
                ComparabilityStatus: null,
                AchievementRate: m.AchievementRate,
                QuestionCount: m.QuestionCount,
                DisplayLabel: displayLabel,
                EvidenceRefs: m.EvidenceRefs,
                ReasonCodes: masteryLabel.HasValue ? [$"ACHIEVEMENT_RATE:{m.AchievementRate:P0}"] : ["BELOW_MIN_QUESTIONS"],
                Limitations: limitations);
        }).ToList();
    }

    private static IReadOnlyList<AssessmentItem> EvaluateCognitiveBuckets(IReadOnlyList<CognitiveBucketMetric> metrics)
    {
        return metrics.Select(m =>
        {
            AssessmentStatus status;
            MasteryLabel? label;
            var limitations = new List<string>();

            if (m.QuestionCount < MinQuestionsForMastery)
            {
                status = AssessmentStatus.INSUFFICIENT_DATA;
                label = null;
                limitations.Add("BELOW_MIN_QUESTION_COUNT");
            }
            else
            {
                status = AssessmentStatus.EVALUATED;
                label = m.AchievementRate >= GoodThreshold ? MasteryLabel.GOOD
                    : m.AchievementRate >= PartialThreshold ? MasteryLabel.PARTIAL
                    : MasteryLabel.NEEDS_IMPROVEMENT;
            }

            var bucketVN = m.Bucket switch
            {
                "RECOGNIZE" => "Nhận biết",
                "UNDERSTAND" => "Thông hiểu",
                "APPLY" => "Vận dụng",
                _ => m.Bucket
            };

            return new AssessmentItem(
                AssessmentId: $"COGNITIVE:{m.Bucket}",
                Dimension: AssessmentDimension.COGNITIVE,
                TargetRef: m.Bucket,
                Status: status,
                MasteryLabel: label,
                TrendStatus: null,
                ComparabilityStatus: null,
                AchievementRate: m.AchievementRate,
                QuestionCount: m.QuestionCount,
                DisplayLabel: label.HasValue ? $"{bucketVN}: {(label == MasteryLabel.GOOD ? "Tốt" : label == MasteryLabel.PARTIAL ? "Một phần" : "Cần cải thiện")}" : $"{bucketVN}: Chưa đủ dữ liệu",
                EvidenceRefs: m.EvidenceRefs,
                ReasonCodes: label.HasValue ? [$"ACHIEVEMENT_RATE:{m.AchievementRate:P0}"] : ["BELOW_MIN_QUESTIONS"],
                Limitations: limitations);
        }).ToList();
    }

    private static AssessmentItem? EvaluateTrend(TrendWindow? trend, int assignmentCount)
    {
        if (assignmentCount < 6)
        {
            return new AssessmentItem(
                AssessmentId: "TREND:SUBJECT",
                Dimension: AssessmentDimension.TREND,
                TargetRef: "SUBJECT",
                Status: AssessmentStatus.INSUFFICIENT_DATA,
                MasteryLabel: null,
                TrendStatus: AssessmentTrendStatus.INSUFFICIENT_DATA,
                ComparabilityStatus: null,
                AchievementRate: null,
                QuestionCount: null,
                DisplayLabel: "Chưa đủ dữ liệu để nhận xét xu hướng",
                EvidenceRefs: [],
                ReasonCodes: ["BELOW_MIN_ASSIGNMENTS_FOR_TREND"],
                Limitations: ["BELOW_MIN_6_ASSIGNMENTS"]);
        }

        if (trend is null) return null;

        var delta = trend.DeltaPercent ?? 0m;
        var trendStatus = delta >= 10m ? AssessmentTrendStatus.UP
            : delta <= -10m ? AssessmentTrendStatus.DOWN
            : AssessmentTrendStatus.STABLE;

        var displayLabel = (trendStatus, trend.ComparabilityStatus) switch
        {
            (AssessmentTrendStatus.UP, ComparabilityStatus.STRUCTURALLY_COMPARABLE) => "Điểm số có dấu hiệu cải thiện",
            (AssessmentTrendStatus.UP, _) => "Điểm số tăng (cấu trúc đề chưa xác nhận tương đồng)",
            (AssessmentTrendStatus.DOWN, _) => "Điểm số có xu hướng giảm",
            (AssessmentTrendStatus.STABLE, _) => "Điểm số ổn định",
            _ => "Chưa xác định xu hướng"
        };

        return new AssessmentItem(
            AssessmentId: "TREND:SUBJECT",
            Dimension: AssessmentDimension.TREND,
            TargetRef: "SUBJECT",
            Status: AssessmentStatus.EVALUATED,
            MasteryLabel: null,
            TrendStatus: trendStatus,
            ComparabilityStatus: trend.ComparabilityStatus,
            AchievementRate: null,
            QuestionCount: null,
            DisplayLabel: displayLabel,
            EvidenceRefs: [],
            ReasonCodes: [$"DELTA:{delta:F1}pp", $"COMPARABILITY:{trend.ComparabilityStatus}"],
            Limitations: trend.ComparabilityStatus != ComparabilityStatus.STRUCTURALLY_COMPARABLE
                ? ["NOT_STRUCTURALLY_COMPARABLE"]
                : []);
    }

    private static AssessmentItem EvaluateErrors(ErrorSignalSummary errors)
    {
        if (errors.TotalObservedSignals == 0)
        {
            return new AssessmentItem(
                AssessmentId: "ERROR:ESSAY",
                Dimension: AssessmentDimension.ERROR,
                TargetRef: "ESSAY",
                Status: AssessmentStatus.INSUFFICIENT_DATA,
                MasteryLabel: null, TrendStatus: null, ComparabilityStatus: null,
                AchievementRate: null, QuestionCount: null,
                DisplayLabel: "Chưa có dữ liệu lỗi tự luận",
                EvidenceRefs: [],
                ReasonCodes: ["INSUFFICIENT_ERROR_EVIDENCE"],
                Limitations: ["NO_ESSAY_STEPS"]);
        }

        var status = errors.HasSufficientEvidence
            ? AssessmentStatus.EVALUATED
            : AssessmentStatus.INSUFFICIENT_DATA;

        return new AssessmentItem(
            AssessmentId: "ERROR:ESSAY",
            Dimension: AssessmentDimension.ERROR,
            TargetRef: "ESSAY",
            Status: status,
            MasteryLabel: null, TrendStatus: null, ComparabilityStatus: null,
            AchievementRate: null,
            QuestionCount: errors.TotalObservedSignals,
            DisplayLabel: errors.HasSufficientEvidence
                ? $"Phát hiện {errors.VerifiedErrorCount} lỗi đã xác nhận"
                : "Có tín hiệu lỗi nhưng chưa đủ bằng chứng xác nhận",
            EvidenceRefs: [],
            ReasonCodes: errors.VerifiedErrorKinds.Take(3).Select(k => $"VERIFIED_ERROR:{k}").ToList(),
            Limitations: errors.HasSufficientEvidence ? [] : ["AI_SUGGESTED_ONLY"]);
    }

    private static AssessmentItem EvaluateAttendance(AttendanceMetric attendance)
    {
        if (attendance.EligibleSessionCount == 0)
        {
            return new AssessmentItem(
                AssessmentId: "ATTENDANCE:OVERALL",
                Dimension: AssessmentDimension.ATTENDANCE,
                TargetRef: "OVERALL",
                Status: AssessmentStatus.NOT_APPLICABLE,
                MasteryLabel: null, TrendStatus: null, ComparabilityStatus: null,
                AchievementRate: null, QuestionCount: 0,
                DisplayLabel: "Chưa có dữ liệu điểm danh",
                EvidenceRefs: [],
                ReasonCodes: ["NO_ELIGIBLE_SESSIONS"],
                Limitations: []);
        }

        return new AssessmentItem(
            AssessmentId: "ATTENDANCE:OVERALL",
            Dimension: AssessmentDimension.ATTENDANCE,
            TargetRef: "OVERALL",
            Status: AssessmentStatus.EVALUATED,
            MasteryLabel: null, TrendStatus: null, ComparabilityStatus: null,
            AchievementRate: attendance.AttendanceRate,
            QuestionCount: attendance.EligibleSessionCount,
            DisplayLabel: attendance.IsAttendanceConcern
                ? $"Chuyên cần cần chú ý ({attendance.AttendanceRate:P0})"
                : $"Chuyên cần đạt ({attendance.AttendanceRate:P0})",
            EvidenceRefs: [],
            ReasonCodes: attendance.IsAttendanceConcern ? ["ATTENDANCE_CONCERN"] : ["ATTENDANCE_OK"],
            Limitations: []);
    }

    private static AssessmentItem EvaluateCompletion(CompletionMetric completion)
    {
        return new AssessmentItem(
            AssessmentId: "COMPLETION:OVERALL",
            Dimension: AssessmentDimension.COMPLETION,
            TargetRef: "OVERALL",
            Status: completion.GradedAssignmentCount == 0
                ? AssessmentStatus.INSUFFICIENT_DATA
                : AssessmentStatus.EVALUATED,
            MasteryLabel: null, TrendStatus: null, ComparabilityStatus: null,
            AchievementRate: completion.CompletionRate,
            QuestionCount: completion.TotalQuestionCount,
            DisplayLabel: $"Hoàn thành {completion.GradedAssignmentCount}/{completion.TotalEligibleAssignments} bài",
            EvidenceRefs: [],
            ReasonCodes: [$"GRADED:{completion.GradedAssignmentCount}", $"BLANK:{completion.BlankQuestionCount}"],
            Limitations: []);
    }

    private static IReadOnlyList<HighlightItem> SelectHighlights(
        IReadOnlyList<AssessmentItem> allItems,
        string kind,
        int maxCount)
    {
        var isStrength = kind == "STRENGTH";
        var eligible = allItems
            .Where(item => item.Status == AssessmentStatus.EVALUATED && item.MasteryLabel.HasValue)
            .ToList();

        var candidates = eligible.Where(item =>
            isStrength
                ? item.MasteryLabel == MasteryLabel.GOOD
                : item.MasteryLabel == MasteryLabel.NEEDS_IMPROVEMENT).ToList();

        var sorted = candidates
            .OrderByDescending(item => isStrength
                ? item.AchievementRate ?? 0
                : 1.0 - (item.AchievementRate ?? 1))
            .ThenByDescending(item => item.QuestionCount ?? 0)
            .ThenBy(item => item.Dimension == AssessmentDimension.KNOWLEDGE ? 0 : 1)
            .ThenBy(item => item.AssessmentId)
            .ToList();

        var selected = new List<AssessmentItem>();
        var selectedRefs = new HashSet<string>();

        foreach (var item in sorted)
        {
            if (selected.Count >= maxCount) break;
            var isRedundant = selectedRefs.Any(existingId =>
                existingId.StartsWith(item.TargetRef + ".", StringComparison.OrdinalIgnoreCase));

            if (!isRedundant)
            {
                selected.Add(item);
                selectedRefs.Add(item.AssessmentId);
            }
        }

        return selected.Select((item, i) => new HighlightItem(
            AssessmentRef: item.AssessmentId,
            Kind: kind,
            PriorityRank: i + 1,
            ReasonCodes: item.ReasonCodes.ToList())).ToList();
    }

    private static IReadOnlyList<ReviewPriorityItem> BuildReviewPriorities(
        IReadOnlyList<AssessmentItem> allItems,
        int maxCount)
    {
        var candidates = allItems
            .Where(item => item.Status == AssessmentStatus.EVALUATED
                        && item.MasteryLabel == MasteryLabel.NEEDS_IMPROVEMENT
                        && item.Dimension == AssessmentDimension.KNOWLEDGE)
            .OrderBy(item => item.AchievementRate ?? 0)
            .ThenByDescending(item => item.QuestionCount ?? 0)
            .ThenBy(item => item.AssessmentId)
            .Take(maxCount)
            .ToList();

        return candidates.Select((item, i) => new ReviewPriorityItem(
            TargetRef: item.TargetRef,
            SourceAssessmentRefs: [item.AssessmentId],
            PriorityRank: i + 1,
            ReasonCode: "NEEDS_IMPROVEMENT")).ToList();
    }
}

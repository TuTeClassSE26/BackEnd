using TuteClass.Application.Services.Analytics.Models;

namespace TuteClass.Application.Services.Analytics;

/// <summary>
/// Tier 3: Evaluates student assessment profile (fullAssessment + highlights + review priorities).
/// </summary>
public sealed class StudentAssessmentProcessor
{
    private const string PolicyVersion = "1.0";
    private const double GoodThreshold = 0.80;
    private const double PartialThreshold = 0.60;
    private const int MinQuestionsForMastery = 3;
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

        // Highlights keep full eligible lists for UI; review priorities are capped (§5.7).
        var strengths = SelectHighlights(allItems, "STRENGTH");
        var weaknesses = SelectHighlights(allItems, "WEAKNESS");
        var reviewPriorities = BuildReviewPriorities(allItems);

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

            var statusLabel = displayLabel;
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
                DisplayLabel: $"{m.DisplayName}: {statusLabel}",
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

        // DeltaPercent is ScoreOn10 delta (avg recent − avg prior), not 0–100 percentage points.
        var delta = trend.DeltaPercent ?? 0m;
        var trendStatus = delta >= 1.0m ? AssessmentTrendStatus.UP
            : delta <= -1.0m ? AssessmentTrendStatus.DOWN
            : AssessmentTrendStatus.STABLE;

        // Keep display qualitative for AI narrative; exact Δ stays in reasonCodes for grounding.
        var displayLabel = (trendStatus, trend.ComparabilityStatus) switch
        {
            (AssessmentTrendStatus.UP, ComparabilityStatus.STRUCTURALLY_COMPARABLE) =>
                "Điểm số gần đây có dấu hiệu tăng",
            (AssessmentTrendStatus.UP, _) =>
                "Điểm số gần đây tăng (cấu trúc đề chưa xác nhận tương đồng)",
            (AssessmentTrendStatus.DOWN, _) =>
                "Điểm số gần đây có xu hướng giảm",
            (AssessmentTrendStatus.STABLE, _) =>
                "Điểm số gần đây tương đối ổn định",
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
            ReasonCodes: [$"DELTA_ON10:{delta:F1}", $"COMPARABILITY:{trend.ComparabilityStatus}"],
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

        var reasonCodes = new List<string>();
        reasonCodes.AddRange(errors.VerifiedErrorKinds.Take(3).Select(k => $"VERIFIED_CATEGORY:{k}"));
        reasonCodes.AddRange((errors.VerifiedErrorCodes ?? []).Take(3).Select(c => $"VERIFIED_CODE:{c}"));
        if (reasonCodes.Count == 0)
            reasonCodes.AddRange(errors.VerifiedErrorKinds.Take(3).Select(k => $"VERIFIED_ERROR:{k}"));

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
            ReasonCodes: reasonCodes,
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
                ? "Chuyên cần còn cần chú ý"
                : "Đi học đầy đủ",
            EvidenceRefs: [],
            ReasonCodes: attendance.IsAttendanceConcern
                ? ["ATTENDANCE_CONCERN", $"RATE:{attendance.AttendanceRate:P0}"]
                : ["ATTENDANCE_OK", $"RATE:{attendance.AttendanceRate:P0}"],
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
        string kind)
    {
        return kind == "STRENGTH"
            ? SelectStrengthHighlights(allItems)
            : SelectWeaknessHighlights(allItems);
    }

    /// <summary>
    /// Strength overview: roll up to Chapter/Lesson + cognitive.
    /// Orphan Knowledge GOOD (chapter not GOOD) is never shown.
    /// </summary>
    private static IReadOnlyList<HighlightItem> SelectStrengthHighlights(
        IReadOnlyList<AssessmentItem> allItems)
    {
        var good = allItems
            .Where(i => i.Status == AssessmentStatus.EVALUATED && i.MasteryLabel == MasteryLabel.GOOD)
            .ToList();

        var chapters = good.Where(i => IsNodeLevel(i, "CHAPTER"))
            .OrderByDescending(i => i.AchievementRate ?? 0)
            .ThenByDescending(i => i.QuestionCount ?? 0)
            .ThenBy(i => i.AssessmentId)
            .ToList();

        var selected = new List<AssessmentItem>(chapters);
        var selectedKeys = chapters.Select(c => c.TargetRef).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var lesson in good.Where(i => IsNodeLevel(i, "LESSON"))
                     .OrderByDescending(i => i.AchievementRate ?? 0)
                     .ThenByDescending(i => i.QuestionCount ?? 0)
                     .ThenBy(i => i.AssessmentId))
        {
            // Covered by a selected chapter → skip.
            if (selectedKeys.Any(parent => IsDescendantKey(lesson.TargetRef, parent)))
            {
                continue;
            }

            selected.Add(lesson);
            selectedKeys.Add(lesson.TargetRef);
        }

        // Knowledge-level strengths are never highlighted on overview:
        // if chapter is GOOD they roll up; if chapter is not GOOD they are "lẻ" → hide.

        foreach (var cog in good.Where(i => i.Dimension == AssessmentDimension.COGNITIVE)
                     .OrderByDescending(i => i.AchievementRate ?? 0)
                     .ThenBy(i => i.AssessmentId))
        {
            selected.Add(cog);
        }

        return ToHighlights(OrderByCurriculum(selected), "STRENGTH");
    }

    /// <summary>
    /// Weakness overview: roll up like strengths — Chapter/Lesson when the parent is weak;
    /// Knowledge only as a spot weakness when chapter/lesson is not NEEDS_IMPROVEMENT.
    /// </summary>
    private static IReadOnlyList<HighlightItem> SelectWeaknessHighlights(
        IReadOnlyList<AssessmentItem> allItems)
    {
        var weak = allItems
            .Where(i => i.Status == AssessmentStatus.EVALUATED
                        && i.MasteryLabel == MasteryLabel.NEEDS_IMPROVEMENT)
            .ToList();

        var chapters = weak.Where(i => IsNodeLevel(i, "CHAPTER"))
            .OrderBy(i => i.AchievementRate ?? 1)
            .ThenByDescending(i => i.QuestionCount ?? 0)
            .ThenBy(i => i.AssessmentId)
            .ToList();

        var selected = new List<AssessmentItem>(chapters);
        var selectedKeys = chapters.Select(c => c.TargetRef).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var lesson in weak.Where(i => IsNodeLevel(i, "LESSON"))
                     .OrderBy(i => i.AchievementRate ?? 1)
                     .ThenByDescending(i => i.QuestionCount ?? 0)
                     .ThenBy(i => i.AssessmentId))
        {
            if (selectedKeys.Any(parent => IsDescendantKey(lesson.TargetRef, parent)))
            {
                continue;
            }

            selected.Add(lesson);
            selectedKeys.Add(lesson.TargetRef);
        }

        foreach (var knowledge in weak.Where(i => IsNodeLevel(i, "KNOWLEDGE"))
                     .OrderBy(i => i.AchievementRate ?? 1)
                     .ThenByDescending(i => i.QuestionCount ?? 0)
                     .ThenBy(i => i.AssessmentId))
        {
            // Covered by a weak chapter/lesson already shown → skip.
            if (selectedKeys.Any(parent => IsDescendantKey(knowledge.TargetRef, parent)))
            {
                continue;
            }

            selected.Add(knowledge);
            selectedKeys.Add(knowledge.TargetRef);
        }

        foreach (var cog in weak.Where(i => i.Dimension == AssessmentDimension.COGNITIVE)
                     .OrderBy(i => i.AchievementRate ?? 1)
                     .ThenBy(i => i.AssessmentId))
        {
            selected.Add(cog);
        }

        return ToHighlights(OrderByCurriculum(selected), "WEAKNESS");
    }

    /// <summary>UI order: curriculum code (chương → bài → kiến thức), then cognitive.</summary>
    private static List<AssessmentItem> OrderByCurriculum(IReadOnlyList<AssessmentItem> items) =>
        items
            .OrderBy(i => i.Dimension == AssessmentDimension.COGNITIVE ? 1 : 0)
            .ThenBy(i => i.TargetRef, StringComparer.OrdinalIgnoreCase)
            .ThenBy(i => CognitiveBucketRank(i))
            .ThenBy(i => i.AssessmentId, StringComparer.OrdinalIgnoreCase)
            .ToList();

    private static int CognitiveBucketRank(AssessmentItem item)
    {
        if (item.Dimension != AssessmentDimension.COGNITIVE) return 0;
        return item.TargetRef.ToUpperInvariant() switch
        {
            "RECOGNIZE" => 1,
            "UNDERSTAND" => 2,
            "APPLY" => 3,
            _ => 9
        };
    }

    private static IReadOnlyList<HighlightItem> ToHighlights(
        IReadOnlyList<AssessmentItem> items,
        string kind) =>
        items.Select((item, i) => new HighlightItem(
            AssessmentRef: item.AssessmentId,
            Kind: kind,
            PriorityRank: i + 1,
            ReasonCodes: item.ReasonCodes.ToList())).ToList();

    private static bool IsNodeLevel(AssessmentItem item, string level)
    {
        var colon = item.AssessmentId.IndexOf(':');
        if (colon <= 0) return false;
        return item.AssessmentId.AsSpan(0, colon).Equals(level, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsDescendantKey(string childKey, string parentKey) =>
        childKey.StartsWith(parentKey + ".", StringComparison.OrdinalIgnoreCase);

    private static IReadOnlyList<ReviewPriorityItem> BuildReviewPriorities(
        IReadOnlyList<AssessmentItem> allItems)
    {
        // Review targets stay at Knowledge level (actionable ôn tập), independent of UI rollup.
        var candidates = allItems
            .Where(item => item.Status == AssessmentStatus.EVALUATED
                        && item.MasteryLabel == MasteryLabel.NEEDS_IMPROVEMENT
                        && IsNodeLevel(item, "KNOWLEDGE"))
            .OrderBy(item => item.AchievementRate ?? 0)
            .ThenByDescending(item => item.QuestionCount ?? 0)
            .ThenBy(item => item.AssessmentId)
            .Take(MaxReviewPriorities)
            .ToList();

        return candidates.Select((item, i) => new ReviewPriorityItem(
            TargetRef: item.TargetRef,
            SourceAssessmentRefs: [item.AssessmentId],
            PriorityRank: i + 1,
            ReasonCode: "NEEDS_IMPROVEMENT")).ToList();
    }
}

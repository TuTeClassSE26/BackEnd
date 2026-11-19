using TuteClass.Application.Services.Analytics.Models;
using TuteClass.Application.Services.Assignments.Helpers;

namespace TuteClass.Application.Services.Analytics;

/// <summary>Projects V2 analytics/assessment into legacy popup DTOs.</summary>
public static class AssessmentV2Projection
{
    public static StudentOverviewDto ToOverview(
        StudentAnalyticalProfile analytics,
        StudentAssessmentProfileV2 assessment,
        string aiInputHash,
        OverviewSavedCommentDto? savedComment,
        StructuredAIInsightsResult? savedInsights = null,
        StructuredAIInsightsResult? savedHighlightInsights = null,
        string? highlightInputHash = null)
    {
        var strengths = assessment.Strengths
            .Select(h => ResolveHighlightTopic(assessment, h, isStrength: true))
            .Where(t => t is not null)
            .Cast<TopicRateDto>()
            .ToList();
        var weaknesses = assessment.Weaknesses
            .Select(h => ResolveHighlightTopic(assessment, h, isStrength: false))
            .Where(t => t is not null)
            .Cast<TopicRateDto>()
            .ToList();

        return new StudentOverviewDto(
            analytics.AverageScoreOn10,
            StudentAssessmentMapping.MapAcademicLevelOrNull(
                analytics.GradeBand, analytics.Completion.GradedAssignmentCount),
            MapTrend(analytics.SubjectTrend, analytics.Completion.GradedAssignmentCount),
            // SubjectTrend.DeltaPercent is already ScoreOn10 delta (not percentage points).
            analytics.SubjectTrend?.DeltaPercent is decimal d
                ? Math.Round(d, 1)
                : null,
            strengths,
            weaknesses,
            analytics.ScoreSeries
                .Select(p => new OverviewPointDto(p.AssignmentId, p.Title, p.SubmittedAt, p.ScoreOn10))
                .ToList(),
            aiInputHash,
            savedComment,
            savedInsights,
            savedHighlightInsights,
            highlightInputHash);
    }

    public static AssignmentAnalysisDto? ToAssignmentAnalysis(
        UnifiedAssessmentDataset dataset,
        StudentAnalyticalProfile analytics,
        Guid assignmentId,
        string? teacherComment)
    {
        var meta = dataset.AssignmentMetas.FirstOrDefault(m => m.AssignmentId == assignmentId);
        var point = analytics.ScoreSeries.FirstOrDefault(p => p.AssignmentId == assignmentId);
        if (meta is null || point is null)
        {
            return null;
        }

        var prior = analytics.ScoreSeries
            .Where(p => p.SubmittedAt < point.SubmittedAt)
            .OrderByDescending(p => p.SubmittedAt)
            .FirstOrDefault();
        decimal? delta = prior is null ? null : Math.Round(point.ScoreOn10 - prior.ScoreOn10, 1);
        var trend = delta is null ? StudentPopupCodes.Insufficient
            : delta >= 0.3m ? StudentPopupCodes.Up
            : delta <= -0.3m ? StudentPopupCodes.Down
            : StudentPopupCodes.Stable;

        var qs = dataset.QuestionResults
            .Where(q => q.AssignmentId == assignmentId
                        && q.AnswerStatus == AnswerStatus.ANSWERED_GRADED
                        && q.GradingStatus == GradingStatus.FINAL
                        && q.CurriculumRef is { TagConfirmed: true })
            .ToList();

        var topics = qs
            .GroupBy(q => q.CurriculumRef!.KnowledgeKey ?? q.CurriculumRef.KnowledgeId?.ToString() ?? "?")
            .Select(g =>
            {
                var earned = g.Sum(x => x.EarnedScore);
                var possible = g.Sum(x => x.PossibleScore);
                var rate = possible > 0 ? Math.Round(earned / possible, 4) : (decimal?)null;
                var name = g.First().CurriculumRef?.KnowledgeName ?? g.Key;
                return new TopicRateDto(name, rate);
            })
            .OrderBy(t => t.TopicName)
            .ToList();

        var thinking = new[] { "Recognize", "Understand", "Apply" }
            .Select(bucket =>
            {
                var group = qs
                    .Where(q => string.Equals(q.CognitiveLevelRaw, bucket, StringComparison.OrdinalIgnoreCase))
                    .ToList();
                decimal? rate = null;
                if (group.Count > 0)
                {
                    var possible = group.Sum(x => x.PossibleScore);
                    if (possible > 0)
                    {
                        rate = Math.Round(group.Sum(x => x.EarnedScore) / possible, 4);
                    }
                }

                var code = bucket switch
                {
                    "Recognize" => StudentPopupCodes.Remember,
                    "Understand" => StudentPopupCodes.Understand,
                    _ => StudentPopupCodes.Apply
                };
                return new ThinkingLevelDto(code, rate);
            })
            .ToList();

        return new AssignmentAnalysisDto(
            assignmentId,
            meta.Title,
            point.SubmittedAt,
            point.ScoreOn10,
            trend,
            delta,
            topics,
            thinking,
            teacherComment);
    }

    public static string MapTrend(TrendWindow? trend, int gradedCount)
    {
        if (gradedCount < 6 || trend is null)
        {
            return StudentPopupCodes.Insufficient;
        }

        var delta = trend.DeltaPercent ?? 0m;
        return delta >= 1.0m ? StudentPopupCodes.Up
            : delta <= -1.0m ? StudentPopupCodes.Down
            : StudentPopupCodes.Stable;
    }

    private static TopicRateDto? ResolveHighlightTopic(
        StudentAssessmentProfileV2 assessment,
        HighlightItem highlight,
        bool isStrength)
    {
        var item = assessment.FullAssessment
            .FirstOrDefault(a => a.AssessmentId == highlight.AssessmentRef);
        if (item is null)
        {
            return null;
        }

        return new TopicRateDto(
            ResolveHighlightName(item, isStrength, assessment.FullAssessment),
            item.AchievementRate.HasValue ? (decimal)item.AchievementRate.Value : null,
            TargetRef: item.TargetRef,
            Dimension: item.Dimension.ToString(),
            AssessmentId: item.AssessmentId);
    }

    /// <summary>
    /// Overview cards already group by strength/weakness — omit mastery suffixes like ": Tốt".
    /// Cognitive rows use descriptive phrases that match the card tone.
    /// Lesson/knowledge rows include chapter (+ lesson) context.
    /// </summary>
    private static string ResolveHighlightName(
        AssessmentItem item,
        bool isStrength,
        IReadOnlyList<AssessmentItem> fullAssessment)
    {
        if (item.Dimension == AssessmentDimension.COGNITIVE)
        {
            return item.TargetRef switch
            {
                "RECOGNIZE" => isStrength
                    ? "Nắm được kiến thức cơ bản"
                    : "Chưa nắm chắc kiến thức cơ bản",
                "UNDERSTAND" => isStrength
                    ? "Hiểu bản chất, giải thích và phân tích được vấn đề"
                    : "Chưa hiểu rõ bản chất kiến thức",
                "APPLY" => isStrength
                    ? "Biết áp dụng kiến thức để giải quyết bài tập"
                    : "Còn khó khăn khi vận dụng kiến thức để giải quyết bài tập",
                _ => StripMasterySuffix(item.DisplayLabel) ?? item.TargetRef
            };
        }

        if (item.Dimension == AssessmentDimension.KNOWLEDGE)
        {
            return CurriculumHighlightLabel.ForKnowledgeNode(item, fullAssessment);
        }

        return StripMasterySuffix(item.DisplayLabel) ?? item.TargetRef;
    }

    private static string? StripMasterySuffix(string? label)
    {
        if (string.IsNullOrWhiteSpace(label))
        {
            return null;
        }

        ReadOnlySpan<string> suffixes =
        [
            ": Tốt",
            ": Cần cải thiện",
            ": Một phần",
            ": Chưa đủ dữ liệu"
        ];

        foreach (var suffix in suffixes)
        {
            if (label.EndsWith(suffix, StringComparison.Ordinal))
            {
                return label[..^suffix.Length].TrimEnd();
            }
        }

        return label;
    }
}

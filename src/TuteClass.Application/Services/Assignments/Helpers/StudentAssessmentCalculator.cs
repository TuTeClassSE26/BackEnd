using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Assignments.Helpers;

/// <summary>
/// Pure mastery / pace / trend calculator for one student in one subject.
/// </summary>
public static class StudentAssessmentCalculator
{
    public const int MinQuestionsForLabel = 3;
    public const int MinAssignmentsForTrend = 6;
    public const decimal GoodThreshold = 80m;
    public const decimal PartialThreshold = 60m;
    public const decimal FullCreditRatio = 0.9m;
    public const decimal HighScoreThreshold = 70m;
    public const decimal FastTimeThreshold = 0.6m;
    public const decimal TrendDeltaThreshold = 10m;
    public const decimal DifficultyMixTolerance = 15m;
    public const decimal AvoidApplyBlankGap = 30m;
    public const decimal GradeXuatSac = 9.0m;
    public const decimal GradeGioi = 8.0m;
    public const decimal GradeKha = 6.5m;
    public const decimal GradeTrungBinh = 5.0m;
    public const decimal NeedsAttentionMaxOn10 = 5.0m;

    private static readonly JsonSerializerOptions AiJsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };

    public static StudentAssessmentProfile Compute(
        string subjectName,
        IReadOnlyList<AssessmentAssignmentInput> assignments)
    {
        var ordered = assignments
            .OrderBy(a => a.SubmittedAt)
            .ThenBy(a => a.AssignmentId)
            .ToList();

        var scoreSeries = ordered.Select(ToScorePoint).ToList();
        var averageOn10 = scoreSeries.Count == 0
            ? (decimal?)null
            : Round1(scoreSeries.Average(p => p.ScoreOn10));
        var gradeBand = averageOn10 is null ? null : MapGradeBand(averageOn10.Value);
        var needsAttention = averageOn10 is not null && averageOn10.Value < NeedsAttentionMaxOn10;

        var allQuestions = ordered.SelectMany(a => a.Questions).ToList();
        var knowledge = AggregateBy(
            allQuestions.Where(q => q.IncludeInMastery && q.KnowledgeNodeId.HasValue),
            q => q.KnowledgeNodeId!.Value.ToString(),
            q => q.KnowledgeName ?? "Kiến thức",
            q => q.LessonNodeId?.ToString());
        var lessons = AggregateBy(
            allQuestions.Where(q => q.IncludeInMastery && q.LessonNodeId.HasValue),
            q => q.LessonNodeId!.Value.ToString(),
            q => q.LessonName ?? "Bài",
            q => q.ChapterNodeId?.ToString());
        var chapters = AggregateBy(
            allQuestions.Where(q => q.IncludeInMastery && q.ChapterNodeId.HasValue),
            q => q.ChapterNodeId!.Value.ToString(),
            q => q.ChapterName ?? "Chương",
            _ => null);
        var cognitive = AggregateCognitive(allQuestions.Where(q => q.IncludeInMastery && q.CognitiveLevel.HasValue));

        var recentPace = ordered
            .TakeLast(3)
            .Select(ComputePace)
            .ToList();

        var subjectTrend = ComputeSubjectTrend(ordered);
        var chapterTrends = ComputeChapterTrends(ordered);
        var avoidingApply = DetectAvoidApply(cognitive);
        var (errorKind, topSteps) = AggregateFirstErrors(ordered);
        var reviewList = BuildReviewList(knowledge, lessons, ordered);
        var strengths = BuildStrengths(cognitive, chapters, lessons);
        var weaknesses = BuildWeaknesses(cognitive, chapters, lessons, knowledge);
        var trendLabel = subjectTrend is null
            ? null
            : subjectTrend.SufficientData
                ? (subjectTrend.AbilityLabel ?? subjectTrend.ScoreLabel)
                : StudentAssessmentLabels.ChuaDuDuLieu;

        var insufficientData = ordered.Count == 0
            || (knowledge.Count == 0 && cognitive.All(c => !c.SufficientData) && ordered.Count < MinAssignmentsForTrend);

        var aiInput = BuildAiInput(
            subjectName,
            ordered.Count,
            cognitive,
            chapters,
            knowledge,
            recentPace,
            subjectTrend,
            chapterTrends,
            reviewList,
            errorKind,
            ordered);

        return new StudentAssessmentProfile(
            SubjectName: subjectName,
            GradedAssignmentCount: ordered.Count,
            AverageScoreOn10: averageOn10,
            GradeBand: gradeBand,
            NeedsAttention: needsAttention,
            InsufficientData: insufficientData,
            TrendLabel: trendLabel,
            Strengths: strengths,
            Weaknesses: weaknesses,
            ScoreSeries: scoreSeries,
            Knowledge: knowledge,
            Lessons: lessons,
            Chapters: chapters,
            Cognitive: cognitive,
            RecentPace: recentPace,
            SubjectTrend: subjectTrend,
            ChapterTrends: chapterTrends,
            ReviewList: reviewList,
            AvoidingApply: avoidingApply,
            DominantFirstErrorKind: errorKind,
            TopFirstErrorSteps: topSteps,
            AiInput: aiInput);
    }

    public static AssignmentBreakdownResult? BuildAssignmentBreakdown(
        IReadOnlyList<AssessmentAssignmentInput> assignments,
        Guid assignmentId)
    {
        var ordered = assignments
            .OrderBy(a => a.SubmittedAt)
            .ThenBy(a => a.AssignmentId)
            .ToList();
        var index = ordered.FindIndex(a => a.AssignmentId == assignmentId);
        if (index < 0)
        {
            return null;
        }

        var current = ordered[index];
        var point = ToScorePoint(current);
        decimal? previousOn10 = null;
        decimal? delta = null;
        string? trend = null;
        if (index > 0)
        {
            previousOn10 = ToScorePoint(ordered[index - 1]).ScoreOn10;
            delta = Round1(point.ScoreOn10 - previousOn10.Value);
            trend = delta >= 0.3m
                ? StudentAssessmentLabels.Tang
                : delta <= -0.3m
                    ? StudentAssessmentLabels.Giam
                    : StudentAssessmentLabels.OnDinh;
        }

        var knowledge = AggregateBy(
            current.Questions.Where(q => q.IncludeInMastery && q.KnowledgeNodeId.HasValue),
            q => q.KnowledgeNodeId!.Value.ToString(),
            q => q.KnowledgeName ?? "Kiến thức",
            q => q.LessonNodeId?.ToString());
        var cognitive = AggregateCognitive(
            current.Questions.Where(q => q.IncludeInMastery && q.CognitiveLevel.HasValue));

        // Per-assignment groups may be under 3 questions; still return ratios with label Chưa đủ dữ liệu.
        // Popup "Chủ đề" shows every knowledge on the assignment (including mid-band 50–80%).
        var good = knowledge
            .Where(k => k.GradedRatioPercent is >= GoodThreshold)
            .OrderByDescending(k => k.GradedRatioPercent)
            .ToList();
        var weak = knowledge
            .Where(k => k.GradedRatioPercent is not null && k.GradedRatioPercent < PartialThreshold)
            .OrderBy(k => k.GradedRatioPercent)
            .ToList();

        return new AssignmentBreakdownResult(
            current.AssignmentId,
            current.Title,
            current.SubmittedAt,
            point.ScoreOn10,
            point.ScorePercent,
            previousOn10,
            delta,
            trend,
            knowledge,
            good,
            weak,
            cognitive);
    }

    public static string ComputeInputHash(object aiInput)
    {
        var json = JsonSerializer.Serialize(aiInput, AiJsonOptions);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(json));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    public static string MapGradeBand(decimal averageOn10) => averageOn10 switch
    {
        >= GradeXuatSac => StudentAssessmentLabels.XuatSac,
        >= GradeGioi => StudentAssessmentLabels.Gioi,
        >= GradeKha => StudentAssessmentLabels.Kha,
        >= GradeTrungBinh => StudentAssessmentLabels.TrungBinh,
        _ => StudentAssessmentLabels.Kem
    };

    public static string MapMasteryLabel(decimal? gradedRatioPercent, int gradedCount)
    {
        if (gradedCount < MinQuestionsForLabel || gradedRatioPercent is null)
        {
            return StudentAssessmentLabels.ChuaDuDuLieu;
        }

        if (gradedRatioPercent >= GoodThreshold)
        {
            return StudentAssessmentLabels.Tot;
        }

        if (gradedRatioPercent >= PartialThreshold)
        {
            return StudentAssessmentLabels.DatMotPhan;
        }

        return StudentAssessmentLabels.CanCaiThien;
    }

    public static string? MapFirstErrorKind(string? status)
    {
        if (string.IsNullOrWhiteSpace(status))
        {
            return null;
        }

        if (status.Equals("CONSEQUENTIAL_ERROR", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (status.Equals("CALCULATION_ERROR", StringComparison.OrdinalIgnoreCase))
        {
            return StudentAssessmentLabels.SaiTinhToan;
        }

        if (status.Equals("LOGIC_ERROR", StringComparison.OrdinalIgnoreCase)
            || status.Equals("REASONING_ERROR", StringComparison.OrdinalIgnoreCase))
        {
            return StudentAssessmentLabels.SaiLapLuan;
        }

        if (status.Equals("SKIPPED", StringComparison.OrdinalIgnoreCase)
            || status.Equals("MISSING_STEP", StringComparison.OrdinalIgnoreCase))
        {
            return StudentAssessmentLabels.ThieuBuoc;
        }

        return null;
    }

    public static string QuestionCompletionLabel(AssessmentQuestionInput question)
    {
        if (!question.IsAttempted)
        {
            return StudentAssessmentLabels.BoTrong;
        }

        if (question.MaxScore <= 0 || question.EarnedScore is null)
        {
            return StudentAssessmentLabels.BoTrong;
        }

        var ratio = question.EarnedScore.Value / question.MaxScore;
        if (ratio >= FullCreditRatio)
        {
            return StudentAssessmentLabels.TronVen;
        }

        if (ratio > 0)
        {
            return StudentAssessmentLabels.MotPhan;
        }

        return StudentAssessmentLabels.SaiHan;
    }

    private static ScoreSeriesPoint ToScorePoint(AssessmentAssignmentInput assignment)
    {
        var max = assignment.Questions.Sum(q => q.MaxScore);
        var earned = assignment.Questions.Sum(q => q.EarnedScore ?? 0m);
        var percent = max <= 0 ? 0m : Round1(earned / max * 100m);
        var on10 = max <= 0 ? 0m : Round1(earned / max * 10m);
        return new ScoreSeriesPoint(assignment.AssignmentId, assignment.Title, assignment.SubmittedAt, on10, percent);
    }

    private static PaceResult ComputePace(AssessmentAssignmentInput assignment)
    {
        var point = ToScorePoint(assignment);
        if (assignment.DurationMinutes is null or <= 0 || assignment.SubmittedAtExact is null)
        {
            return new PaceResult(assignment.AssignmentId, null, point.ScorePercent, null);
        }

        var usedMinutes = (decimal)(assignment.SubmittedAtExact.Value - assignment.StartedAt).TotalMinutes;
        if (usedMinutes < 0)
        {
            usedMinutes = 0;
        }

        var timeRatio = Round2(usedMinutes / assignment.DurationMinutes.Value);
        var high = point.ScorePercent >= HighScoreThreshold;
        var fast = timeRatio < FastTimeThreshold;
        var style = (fast, high) switch
        {
            (true, true) => StudentAssessmentLabels.NhanhDiemCao,
            (true, false) => StudentAssessmentLabels.NhanhDiemThap,
            (false, true) => StudentAssessmentLabels.ChamDiemCao,
            _ => StudentAssessmentLabels.ChamDiemThap
        };
        return new PaceResult(assignment.AssignmentId, timeRatio, point.ScorePercent, style);
    }

    private static IReadOnlyList<MasteryGroupResult> AggregateBy(
        IEnumerable<AssessmentQuestionInput> questions,
        Func<AssessmentQuestionInput, string> keySelector,
        Func<AssessmentQuestionInput, string> nameSelector,
        Func<AssessmentQuestionInput, string?> parentSelector)
    {
        return questions
            .GroupBy(keySelector)
            .Select(g =>
            {
                var list = g.ToList();
                var graded = list.Where(q => q.IsAttempted && q.EarnedScore.HasValue).ToList();
                var blank = list.Count(q => !q.IsAttempted);
                var gradedMax = graded.Sum(q => q.MaxScore);
                var gradedEarned = graded.Sum(q => q.EarnedScore ?? 0m);
                var allMax = list.Sum(q => q.MaxScore);
                var allEarned = list.Sum(q => q.IsAttempted ? q.EarnedScore ?? 0m : 0m);
                var gradedRatio = gradedMax <= 0 ? (decimal?)null : Round1(gradedEarned / gradedMax * 100m);
                var allRatio = allMax <= 0 ? (decimal?)null : Round1(allEarned / allMax * 100m);
                var label = MapMasteryLabel(gradedRatio, graded.Count);
                return new MasteryGroupResult(
                    g.Key,
                    nameSelector(list[0]),
                    parentSelector(list[0]),
                    gradedRatio,
                    allRatio,
                    graded.Count,
                    list.Count,
                    blank,
                    label,
                    graded.Count >= MinQuestionsForLabel);
            })
            .OrderBy(r => r.Name)
            .ToList();
    }

    private static IReadOnlyList<MasteryGroupResult> AggregateCognitive(
        IEnumerable<AssessmentQuestionInput> questions)
    {
        var byLevel = questions.GroupBy(q => q.CognitiveLevel!.Value).ToDictionary(g => g.Key, g => g.ToList());
        MasteryGroupResult Build(CognitiveLevel level, string name)
        {
            if (!byLevel.TryGetValue(level, out var list) || list.Count == 0)
            {
                return new MasteryGroupResult(
                    level.ToString(),
                    name,
                    null,
                    null,
                    null,
                    0,
                    0,
                    0,
                    StudentAssessmentLabels.ChuaDuDuLieu,
                    false);
            }

            var graded = list.Where(q => q.IsAttempted && q.EarnedScore.HasValue).ToList();
            var blank = list.Count(q => !q.IsAttempted);
            var gradedMax = graded.Sum(q => q.MaxScore);
            var gradedEarned = graded.Sum(q => q.EarnedScore ?? 0m);
            var allMax = list.Sum(q => q.MaxScore);
            var allEarned = list.Sum(q => q.IsAttempted ? q.EarnedScore ?? 0m : 0m);
            var gradedRatio = gradedMax <= 0 ? (decimal?)null : Round1(gradedEarned / gradedMax * 100m);
            var allRatio = allMax <= 0 ? (decimal?)null : Round1(allEarned / allMax * 100m);
            return new MasteryGroupResult(
                level.ToString(),
                name,
                null,
                gradedRatio,
                allRatio,
                graded.Count,
                list.Count,
                blank,
                MapMasteryLabel(gradedRatio, graded.Count),
                graded.Count >= MinQuestionsForLabel);
        }

        return
        [
            Build(CognitiveLevel.Recognize, "Nhận biết"),
            Build(CognitiveLevel.Understand, "Thông hiểu"),
            Build(CognitiveLevel.Apply, "Vận dụng")
        ];
    }

    private static TrendResult? ComputeSubjectTrend(IReadOnlyList<AssessmentAssignmentInput> ordered)
    {
        if (ordered.Count < MinAssignmentsForTrend)
        {
            return new TrendResult(
                "subject",
                "Cả môn",
                null,
                null,
                null,
                StudentAssessmentLabels.ChuaDuDuLieu,
                false,
                null,
                false);
        }

        var previous = ordered.TakeLast(6).Take(3).ToList();
        var recent = ordered.TakeLast(3).ToList();
        var prevPct = AveragePercent(previous);
        var recentPct = AveragePercent(recent);
        var delta = Round1(recentPct - prevPct);
        var scoreLabel = MapTrendScoreLabel(delta);
        var comparable = IsComparableDifficulty(previous, recent);
        var ability = comparable
            ? scoreLabel switch
            {
                StudentAssessmentLabels.Tang => StudentAssessmentLabels.TienBo,
                StudentAssessmentLabels.Giam => StudentAssessmentLabels.DiXuong,
                _ => StudentAssessmentLabels.OnDinh
            }
            : null;

        return new TrendResult(
            "subject",
            "Cả môn",
            prevPct,
            recentPct,
            delta,
            scoreLabel,
            comparable,
            ability,
            true);
    }

    private static IReadOnlyList<TrendResult> ComputeChapterTrends(
        IReadOnlyList<AssessmentAssignmentInput> ordered)
    {
        if (ordered.Count < MinAssignmentsForTrend)
        {
            return [];
        }

        var previous = ordered.TakeLast(6).Take(3).ToList();
        var recent = ordered.TakeLast(3).ToList();
        var chapterIds = previous.Concat(recent)
            .SelectMany(a => a.Questions)
            .Where(q => q.IncludeInMastery && q.ChapterNodeId.HasValue)
            .Select(q => q.ChapterNodeId!.Value)
            .Distinct();

        var results = new List<TrendResult>();
        foreach (var chapterId in chapterIds)
        {
            var name = previous.Concat(recent)
                .SelectMany(a => a.Questions)
                .First(q => q.ChapterNodeId == chapterId)
                .ChapterName ?? "Chương";
            var prevQs = previous.SelectMany(a => a.Questions)
                .Where(q => q.ChapterNodeId == chapterId && q.IncludeInMastery && q.IsAttempted && q.EarnedScore.HasValue)
                .ToList();
            var recentQs = recent.SelectMany(a => a.Questions)
                .Where(q => q.ChapterNodeId == chapterId && q.IncludeInMastery && q.IsAttempted && q.EarnedScore.HasValue)
                .ToList();
            if (prevQs.Count < MinQuestionsForLabel || recentQs.Count < MinQuestionsForLabel)
            {
                continue;
            }

            var prevPct = RatioPercent(prevQs);
            var recentPct = RatioPercent(recentQs);
            if (prevPct is null || recentPct is null)
            {
                continue;
            }

            var delta = Round1(recentPct.Value - prevPct.Value);
            var scoreLabel = MapTrendScoreLabel(delta);
            results.Add(new TrendResult(
                chapterId.ToString(),
                name,
                prevPct,
                recentPct,
                delta,
                scoreLabel,
                true,
                scoreLabel switch
                {
                    StudentAssessmentLabels.Tang => StudentAssessmentLabels.TienBo,
                    StudentAssessmentLabels.Giam => StudentAssessmentLabels.DiXuong,
                    _ => StudentAssessmentLabels.OnDinh
                },
                true));
        }

        return results;
    }

    private static bool IsComparableDifficulty(
        IReadOnlyList<AssessmentAssignmentInput> previous,
        IReadOnlyList<AssessmentAssignmentInput> recent)
    {
        var prevMix = CognitiveMaxShare(previous);
        var recentMix = CognitiveMaxShare(recent);
        foreach (CognitiveLevel level in Enum.GetValues<CognitiveLevel>())
        {
            prevMix.TryGetValue(level, out var p);
            recentMix.TryGetValue(level, out var r);
            if (Math.Abs(p - r) > DifficultyMixTolerance)
            {
                return false;
            }
        }

        var prevChapters = previous.SelectMany(a => a.Questions)
            .Where(q => q.ChapterNodeId.HasValue)
            .Select(q => q.ChapterNodeId!.Value)
            .ToHashSet();
        var recentMax = recent.SelectMany(a => a.Questions).Sum(q => q.MaxScore);
        if (recentMax <= 0)
        {
            return false;
        }

        var recentOverlapMax = recent.SelectMany(a => a.Questions)
            .Where(q => q.ChapterNodeId.HasValue && prevChapters.Contains(q.ChapterNodeId.Value))
            .Sum(q => q.MaxScore);
        return recentOverlapMax / recentMax >= 0.5m;
    }

    private static Dictionary<CognitiveLevel, decimal> CognitiveMaxShare(
        IReadOnlyList<AssessmentAssignmentInput> window)
    {
        var qs = window.SelectMany(a => a.Questions)
            .Where(q => q.IncludeInMastery && q.CognitiveLevel.HasValue)
            .ToList();
        var total = qs.Sum(q => q.MaxScore);
        var result = new Dictionary<CognitiveLevel, decimal>();
        if (total <= 0)
        {
            return result;
        }

        foreach (var g in qs.GroupBy(q => q.CognitiveLevel!.Value))
        {
            result[g.Key] = g.Sum(q => q.MaxScore) / total * 100m;
        }

        return result;
    }

    private static bool DetectAvoidApply(IReadOnlyList<MasteryGroupResult> cognitive)
    {
        var recognize = cognitive.FirstOrDefault(c => c.Key == CognitiveLevel.Recognize.ToString());
        var apply = cognitive.FirstOrDefault(c => c.Key == CognitiveLevel.Apply.ToString());
        if (recognize is null || apply is null
            || recognize.TotalCount < MinQuestionsForLabel
            || apply.TotalCount < MinQuestionsForLabel)
        {
            return false;
        }

        var recognizeBlank = recognize.TotalCount == 0
            ? 0m
            : (decimal)recognize.BlankCount / recognize.TotalCount * 100m;
        var applyBlank = apply.TotalCount == 0
            ? 0m
            : (decimal)apply.BlankCount / apply.TotalCount * 100m;
        return applyBlank - recognizeBlank >= AvoidApplyBlankGap;
    }

    private static (string? Kind, IReadOnlyList<string> Steps) AggregateFirstErrors(
        IReadOnlyList<AssessmentAssignmentInput> ordered)
    {
        var recent = ordered.TakeLast(3).ToList();
        var kinds = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var steps = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var q in recent.SelectMany(a => a.Questions).Where(q => q.HasStepGrading))
        {
            if (!string.IsNullOrWhiteSpace(q.FirstErrorKind))
            {
                kinds[q.FirstErrorKind!] = kinds.GetValueOrDefault(q.FirstErrorKind!) + 1;
            }

            if (!string.IsNullOrWhiteSpace(q.FirstErrorStepName))
            {
                steps[q.FirstErrorStepName!] = steps.GetValueOrDefault(q.FirstErrorStepName!) + 1;
            }
        }

        var dominant = kinds
            .OrderByDescending(kv => kv.Value)
            .ThenBy(kv => kv.Key)
            .Select(kv => kv.Key)
            .FirstOrDefault();
        var topSteps = steps
            .Where(kv => kv.Value >= 2)
            .OrderByDescending(kv => kv.Value)
            .ThenBy(kv => kv.Key)
            .Select(kv => kv.Key)
            .Take(3)
            .ToList();
        return (dominant, topSteps);
    }

    private static IReadOnlyList<ReviewItem> BuildReviewList(
        IReadOnlyList<MasteryGroupResult> knowledge,
        IReadOnlyList<MasteryGroupResult> lessons,
        IReadOnlyList<AssessmentAssignmentInput> ordered)
    {
        var items = new List<ReviewItem>();
        var recentAssignmentIds = ordered.TakeLast(1).Select(a => a.AssignmentId).ToHashSet();
        var recentKnowledgeIds = ordered
            .Where(a => recentAssignmentIds.Contains(a.AssignmentId))
            .SelectMany(a => a.Questions)
            .Where(q => q.KnowledgeNodeId.HasValue)
            .Select(q => q.KnowledgeNodeId!.Value.ToString())
            .ToHashSet(StringComparer.Ordinal);

        foreach (var k in knowledge
                     .Where(k => k.SufficientData && k.Label == StudentAssessmentLabels.CanCaiThien)
                     .OrderByDescending(k => recentKnowledgeIds.Contains(k.Key))
                     .ThenBy(k => k.GradedRatioPercent)
                     .ThenBy(k => k.Name))
        {
            if (items.Count >= 3)
            {
                break;
            }

            items.Add(new ReviewItem(
                k.Name,
                "knowledge",
                k.GradedRatioPercent,
                k.GradedCount));
        }

        var weakByLesson = knowledge
            .Where(k => k.SufficientData
                        && k.Label == StudentAssessmentLabels.CanCaiThien
                        && !string.IsNullOrWhiteSpace(k.ParentKey))
            .GroupBy(k => k.ParentKey!)
            .Where(g => g.Count() >= 2);
        foreach (var g in weakByLesson)
        {
            if (items.Count >= 3)
            {
                break;
            }

            var lesson = lessons.FirstOrDefault(l => l.Key == g.Key);
            var name = lesson?.Name ?? "Bài";
            if (items.Any(i => i.Text.Contains(name, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            items.Add(new ReviewItem(
                name,
                "lesson",
                lesson?.GradedRatioPercent,
                g.Sum(x => x.GradedCount)));
        }

        var (_, topSteps) = AggregateFirstErrors(ordered);
        foreach (var step in topSteps)
        {
            if (items.Count >= 3)
            {
                break;
            }

            items.Add(new ReviewItem($"Ôn bước {step}", "step", null, 0));
        }

        return items.Take(3).ToList();
    }

    public const int MaxStrengthItems = 5;
    public const int MaxWeaknessItems = 6;

    private static readonly string[] CognitiveOrder =
    [
        CognitiveLevel.Recognize.ToString(),
        CognitiveLevel.Understand.ToString(),
        CognitiveLevel.Apply.ToString()
    ];

    private static string CognitiveInsightName(MasteryGroupResult g, bool isStrength) => g.Key switch
    {
        nameof(CognitiveLevel.Recognize) => isStrength
            ? "Nắm được kiến thức cơ bản"
            : "Chưa nắm chắc kiến thức cơ bản",
        nameof(CognitiveLevel.Understand) => isStrength
            ? "Hiểu bản chất, giải thích và phân tích được vấn đề"
            : "Chưa hiểu rõ bản chất kiến thức",
        nameof(CognitiveLevel.Apply) => isStrength
            ? "Biết áp dụng kiến thức để giải quyết bài tập"
            : "Còn khó khăn khi vận dụng kiến thức để giải quyết bài tập",
        _ => g.Name
    };

    private static int CognitiveSortIndex(string key)
    {
        var index = Array.IndexOf(CognitiveOrder, key);
        return index < 0 ? int.MaxValue : index;
    }

    /// <summary>
    /// Two independent axes: cognitive Tot, then curriculum (chapter → lesson).
    /// Never use knowledge outcomes or Đạt một phần as strengths. Do not pad.
    /// </summary>
    private static IReadOnlyList<StrengthWeaknessItem> BuildStrengths(
        IReadOnlyList<MasteryGroupResult> cognitive,
        IReadOnlyList<MasteryGroupResult> chapters,
        IReadOnlyList<MasteryGroupResult> lessons)
    {
        var items = new List<StrengthWeaknessItem>();

        foreach (var level in cognitive
                     .Where(g => g.SufficientData && g.Label == StudentAssessmentLabels.Tot)
                     .OrderBy(g => CognitiveSortIndex(g.Key)))
        {
            if (items.Count >= MaxStrengthItems)
            {
                break;
            }

            items.Add(new StrengthWeaknessItem(
                CognitiveInsightName(level, isStrength: true),
                "cognitive",
                level.Label,
                level.GradedRatioPercent,
                level.GradedCount));
        }

        var chapterAdded = false;
        foreach (var chapter in chapters
                     .Where(g => g.SufficientData && g.Label == StudentAssessmentLabels.Tot)
                     .OrderByDescending(g => g.GradedRatioPercent)
                     .ThenBy(g => g.Name))
        {
            if (items.Count >= MaxStrengthItems)
            {
                break;
            }

            items.Add(new StrengthWeaknessItem(
                chapter.Name, "chapter", chapter.Label, chapter.GradedRatioPercent, chapter.GradedCount));
            chapterAdded = true;
        }

        if (chapterAdded)
        {
            return items;
        }

        foreach (var lesson in lessons
                     .Where(g => g.SufficientData && g.Label == StudentAssessmentLabels.Tot)
                     .OrderByDescending(g => g.GradedRatioPercent)
                     .ThenBy(g => g.Name))
        {
            if (items.Count >= MaxStrengthItems)
            {
                break;
            }

            items.Add(new StrengthWeaknessItem(
                lesson.Name, "lesson", lesson.Label, lesson.GradedRatioPercent, lesson.GradedCount));
        }

        return items;
    }

    /// <summary>
    /// Cognitive CanCaiThien first (independent axis), then Chapter → Lesson → Knowledge.
    /// Đạt một phần is excluded. Skip curriculum children when a parent is already listed.
    /// </summary>
    private static IReadOnlyList<StrengthWeaknessItem> BuildWeaknesses(
        IReadOnlyList<MasteryGroupResult> cognitive,
        IReadOnlyList<MasteryGroupResult> chapters,
        IReadOnlyList<MasteryGroupResult> lessons,
        IReadOnlyList<MasteryGroupResult> knowledge)
    {
        static bool IsWeak(MasteryGroupResult g) =>
            g.SufficientData && g.Label == StudentAssessmentLabels.CanCaiThien;

        var items = new List<StrengthWeaknessItem>();
        var coveredChapters = new HashSet<string>(StringComparer.Ordinal);
        var coveredLessons = new HashSet<string>(StringComparer.Ordinal);

        foreach (var level in cognitive
                     .Where(IsWeak)
                     .OrderBy(g => CognitiveSortIndex(g.Key)))
        {
            if (items.Count >= MaxWeaknessItems)
            {
                break;
            }

            items.Add(new StrengthWeaknessItem(
                CognitiveInsightName(level, isStrength: false),
                "cognitive",
                level.Label,
                level.GradedRatioPercent,
                level.GradedCount));
        }

        foreach (var chapter in chapters
                     .Where(IsWeak)
                     .OrderBy(g => g.GradedRatioPercent)
                     .ThenBy(g => g.Name))
        {
            if (items.Count >= MaxWeaknessItems)
            {
                break;
            }

            items.Add(new StrengthWeaknessItem(
                chapter.Name, "chapter", chapter.Label, chapter.GradedRatioPercent, chapter.GradedCount));
            coveredChapters.Add(chapter.Key);
        }

        foreach (var lesson in lessons
                     .Where(IsWeak)
                     .OrderBy(g => g.GradedRatioPercent)
                     .ThenBy(g => g.Name))
        {
            if (items.Count >= MaxWeaknessItems)
            {
                break;
            }

            if (lesson.ParentKey is not null && coveredChapters.Contains(lesson.ParentKey))
            {
                continue;
            }

            items.Add(new StrengthWeaknessItem(
                lesson.Name, "lesson", lesson.Label, lesson.GradedRatioPercent, lesson.GradedCount));
            coveredLessons.Add(lesson.Key);
        }

        var lessonByKey = lessons.ToDictionary(l => l.Key, StringComparer.Ordinal);
        foreach (var node in knowledge
                     .Where(IsWeak)
                     .OrderBy(g => g.GradedRatioPercent)
                     .ThenBy(g => g.Name))
        {
            if (items.Count >= MaxWeaknessItems)
            {
                break;
            }

            if (node.ParentKey is not null && coveredLessons.Contains(node.ParentKey))
            {
                continue;
            }

            if (node.ParentKey is not null
                && lessonByKey.TryGetValue(node.ParentKey, out var parentLesson)
                && parentLesson.ParentKey is not null
                && coveredChapters.Contains(parentLesson.ParentKey))
            {
                continue;
            }

            items.Add(new StrengthWeaknessItem(
                node.Name, "knowledge", node.Label, node.GradedRatioPercent, node.GradedCount));
        }

        return items;
    }

    private static object BuildAiInput(
        string subjectName,
        int gradedCount,
        IReadOnlyList<MasteryGroupResult> cognitive,
        IReadOnlyList<MasteryGroupResult> chapters,
        IReadOnlyList<MasteryGroupResult> knowledge,
        IReadOnlyList<PaceResult> recentPace,
        TrendResult? subjectTrend,
        IReadOnlyList<TrendResult> chapterTrends,
        IReadOnlyList<ReviewItem> reviewList,
        string? errorKind,
        IReadOnlyList<AssessmentAssignmentInput> ordered)
    {
        object Cog(MasteryGroupResult g) => new
        {
            tyLeDiemCauDaCham = g.GradedRatioPercent,
            tyLeDiemToanBo = g.AllRatioPercent,
            soCauDaCham = g.GradedCount,
            tongSoCau = g.TotalCount,
            soCauBoTrong = g.BlankCount,
            nhan = g.Label
        };

        var confirmed = ordered
            .SelectMany(a => a.Questions)
            .Where(q => q.HasStepGrading)
            .ToList();
        var withFirst = confirmed.Where(q => !string.IsNullOrWhiteSpace(q.FirstErrorKind)).ToList();
        var recentWithFirst = ordered.TakeLast(3)
            .SelectMany(a => a.Questions)
            .Where(q => q.HasStepGrading && !string.IsNullOrWhiteSpace(q.FirstErrorKind))
            .ToList();

        // Keys must match AI output convention: "mon" or full chapter/lesson display name.
        var xuHuong = new Dictionary<string, object?>();
        if (subjectTrend is not null && subjectTrend.SufficientData)
        {
            xuHuong["mon"] = new
            {
                truoc = subjectTrend.PreviousPercent,
                gan = subjectTrend.RecentPercent,
                chenhLech = subjectTrend.Delta,
                nhanDiem = subjectTrend.ScoreLabel,
                doKhoTuongDuong = subjectTrend.ComparableDifficulty,
                nhanNangLuc = subjectTrend.AbilityLabel
            };
        }

        foreach (var ct in chapterTrends.Where(t => t.SufficientData))
        {
            xuHuong[ct.Name] = new
            {
                truoc = ct.PreviousPercent,
                gan = ct.RecentPercent,
                chenhLech = ct.Delta,
                nhanDiem = ct.ScoreLabel,
                doKhoTuongDuong = ct.ComparableDifficulty,
                nhanNangLuc = ct.AbilityLabel
            };
        }

        return new
        {
            mon = subjectName,
            soBaiDaCham = gradedCount,
            giaiDoan = gradedCount >= MinAssignmentsForTrend
                ? "3 bài gần so với 3 bài trước"
                : "Chưa đủ 6 bài",
            tuDuy = new
            {
                nhanBiet = Cog(cognitive.First(c => c.Key == CognitiveLevel.Recognize.ToString())),
                thongHieu = Cog(cognitive.First(c => c.Key == CognitiveLevel.Understand.ToString())),
                vanDung = Cog(cognitive.First(c => c.Key == CognitiveLevel.Apply.ToString()))
            },
            nhipBaBaiGan = recentPace.Select(p => new
            {
                tyLeThoiGian = p.TimeRatio,
                diemToanBo = p.ScorePercent,
                kieu = p.Style
            }),
            chuong = chapters.Where(c => c.SufficientData).Select(c => new
            {
                ten = c.Name,
                dung = c.GradedRatioPercent,
                soCau = c.GradedCount,
                nhan = c.Label
            }),
            kienThucCanChuY = knowledge
                .Where(k => k.SufficientData && k.Label == StudentAssessmentLabels.CanCaiThien)
                .Select(k => new
                {
                    ten = k.Name,
                    dung = k.GradedRatioPercent,
                    soCau = k.GradedCount,
                    nhan = k.Label
                }),
            kieuSai = new
            {
                daXacNhan = new
                {
                    soBaiChamBuoc = confirmed.Count,
                    soBaiCoLoiDauTien = withFirst.Count,
                    khongCoLoi = confirmed.Count - withFirst.Count,
                    saiTinhToan = withFirst.Count(q => q.FirstErrorKind == StudentAssessmentLabels.SaiTinhToan),
                    saiLapLuan = withFirst.Count(q => q.FirstErrorKind == StudentAssessmentLabels.SaiLapLuan),
                    thieuBuoc = withFirst.Count(q => q.FirstErrorKind == StudentAssessmentLabels.ThieuBuoc),
                    hayGap = errorKind,
                    baBaiGan = new
                    {
                        soBaiCoLoiDauTien = recentWithFirst.Count,
                        saiTinhToan = recentWithFirst.Count(q => q.FirstErrorKind == StudentAssessmentLabels.SaiTinhToan)
                    }
                },
                coDauHieu = new { soCau = 0 },
                chuaXacDinh = new
                {
                    soBai = ordered.Count(a => a.Questions.Any(q =>
                        q.IsAttempted && (q.EarnedScore ?? 0) < q.MaxScore && !q.HasStepGrading))
                }
            },
            xuHuong,
            // Structured list so the model cannot invent review topics outside backend choices.
            nenOn = reviewList.Select((r, index) => new
            {
                uuTien = index + 1,
                noiDung = r.Text,
                dung = r.RatioPercent,
                soCau = r.QuestionCount,
                nhan = r.RatioPercent is null
                    ? null
                    : MapMasteryLabel(r.RatioPercent, Math.Max(r.QuestionCount, MinQuestionsForLabel))
            }).ToList()
        };
    }

    private static string MapTrendScoreLabel(decimal delta) => delta switch
    {
        >= TrendDeltaThreshold => StudentAssessmentLabels.Tang,
        <= -TrendDeltaThreshold => StudentAssessmentLabels.Giam,
        _ => StudentAssessmentLabels.OnDinh
    };

    private static decimal AveragePercent(IReadOnlyList<AssessmentAssignmentInput> window) =>
        Round1(window.Select(ToScorePoint).Average(p => p.ScorePercent));

    private static decimal? RatioPercent(IReadOnlyList<AssessmentQuestionInput> graded)
    {
        var max = graded.Sum(q => q.MaxScore);
        if (max <= 0)
        {
            return null;
        }

        return Round1(graded.Sum(q => q.EarnedScore ?? 0m) / max * 100m);
    }

    private static decimal Round1(decimal value) => Math.Round(value, 1, MidpointRounding.AwayFromZero);

    private static decimal Round2(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);
}

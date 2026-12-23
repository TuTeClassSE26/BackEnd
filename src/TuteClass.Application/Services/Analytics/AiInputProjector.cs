using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using TuteClass.Application.Services.Analytics.Models;

namespace TuteClass.Application.Services.Analytics;

/// <summary>
/// Tier 4: Projects StudentAssessmentProfileV2 to ScopedInsightRequest for AI.
/// Computes canonical SHA-256 hash.
/// </summary>
public sealed class AiInputProjector(IOptions<AssessmentPipelineOptions>? pipelineOptions = null)
{
    private const string SchemaVersion = "2.7";
    private const string PolicyVersion = "1.0";
    // Bump when AI chat model / prompt packaging changes so insight cache misses.
    private const string GenerationConfigVersionBase = "3.7";
    private const string Locale = "vi-VN";
    private const int MaxAiOverviewWeaknesses = 2;
    private const int MaxAiOverviewStrengths = 1;
    private const int MaxAiReviewTargets = 3;
    private const int BroadWeakChapterThreshold = 3;

    public ScopedInsightRequest BuildRequest(
        StudentAssessmentProfileV2 profile,
        StudentAnalyticalProfile analytics,
        AIInsightScope scope,
        string? targetRef = null)
    {
        var (assessments, evidence, constraints) = scope switch
        {
            AIInsightScope.OVERVIEW => BuildOverviewContext(profile, analytics),
            AIInsightScope.KNOWLEDGE => BuildKnowledgeContext(profile, targetRef),
            AIInsightScope.HIGHLIGHTS => BuildHighlightsContext(profile),
            _ => BuildOverviewContext(profile, analytics)
        };

        var context = BuildContext(profile.Scope, scope, targetRef);

        return new ScopedInsightRequest(
            Scope: scope,
            TargetRef: targetRef,
            SchemaVersion: SchemaVersion,
            PolicyVersion: PolicyVersion,
            GenerationConfigVersion: ResolveGenerationConfigVersion(),
            Context: context,
            Assessments: assessments,
            Evidence: evidence,
            Constraints: constraints,
            StudentPronoun: "em");
    }

    private string ResolveGenerationConfigVersion()
    {
        var model = pipelineOptions?.Value.InsightModelId?.Trim();
        if (string.IsNullOrWhiteSpace(model))
        {
            return GenerationConfigVersionBase;
        }

        return model.Contains(GenerationConfigVersionBase, StringComparison.Ordinal)
            ? model
            : $"{GenerationConfigVersionBase}+{model}";
    }

    public string ComputeCanonicalHash(ScopedInsightRequest request)
    {
        var canonical = new
        {
            scope = request.Scope.ToString(),
            targetRef = request.TargetRef,
            schemaVersion = request.SchemaVersion,
            policyVersion = request.PolicyVersion,
            generationConfigVersion = request.GenerationConfigVersion,
            context = new
            {
                request.Context.ClassId,
                request.Context.StudentId,
                request.Context.SubjectId,
                request.Context.FromUtc,
                // ToUtcExclusive is "today" for the popup, so it is left out on purpose: the
                // fingerprint must only change when the student's data changes, not every day.
                request.Context.Locale
            },
            assessments = request.Assessments
                .OrderBy(a => a.AssessmentId)
                .Select(a => new
                {
                    a.AssessmentId,
                    a.Dimension,
                    a.Status,
                    a.Label,
                    a.StatusLabel,
                    a.AchievementRate
                })
                .ToList(),
            evidence = request.Evidence
                .OrderBy(e => e.EvidenceId)
                .Select(e => new
                {
                    e.EvidenceId,
                    e.AchievementRate,
                    e.QuestionCount,
                    e.EarnedScore,
                    e.PossibleScore
                })
                .ToList(),
            allowedRefs = request.Constraints.AllowedAssessmentRefs.OrderBy(r => r).ToList(),
            forbiddenClaims = request.Constraints.ForbiddenClaims.OrderBy(c => c).ToList(),
            uiStrengths = (request.Constraints.UiStrengths ?? [])
                .Select(h => new { h.AssessmentId, h.TargetRef, h.DisplayName, h.Dimension })
                .ToList(),
            uiWeaknesses = (request.Constraints.UiWeaknesses ?? [])
                .Select(h => new { h.AssessmentId, h.TargetRef, h.DisplayName, h.Dimension })
                .ToList()
        };
        var json = JsonSerializer.Serialize(canonical);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(json));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static AIInsightContext BuildContext(
        AssessmentScope assessmentScope,
        AIInsightScope insightScope,
        string? targetRef) =>
        new(
            Scope: insightScope.ToString(),
            TargetRef: targetRef,
            ClassId: assessmentScope.ClassId,
            StudentId: assessmentScope.StudentId,
            SubjectId: assessmentScope.SubjectId,
            SubjectName: null,
            FromUtc: assessmentScope.FromUtc,
            ToUtcExclusive: assessmentScope.ToUtcExclusive,
            Locale: Locale,
            PolicyVersion: PolicyVersion);

    private static (IReadOnlyList<AIAssessmentRef>, IReadOnlyList<AIEvidenceItem>, AIInsightConstraints)
        BuildOverviewContext(StudentAssessmentProfileV2 profile, StudentAnalyticalProfile analytics)
    {
        // UI keeps full highlights; AI overview gets: all cognitive (tư duy) + 1–2 knowledge
        // priorities + trend/attendance — enough to write a pedagogical paragraph.
        var aiWeaknesses = SelectAiOverviewWeaknesses(profile);
        var aiStrengths = SelectAiOverviewStrengths(profile, analytics.GradeBand);
        var cognitiveItems = profile.FullAssessment
            .Where(i => i.Dimension == AssessmentDimension.COGNITIVE
                        && i.Status == AssessmentStatus.EVALUATED)
            .OrderBy(i => i.AchievementRate ?? 1.0)
            .ToList();
        var contextItems = profile.FullAssessment
            .Where(i => i.Dimension is AssessmentDimension.TREND or AssessmentDimension.ATTENDANCE)
            .ToList();
        var verifiedErrorItem = profile.FullAssessment
            .FirstOrDefault(i => i.Dimension == AssessmentDimension.ERROR
                                 && i.Status == AssessmentStatus.EVALUATED);

        var priorityItems = cognitiveItems
            .Concat(aiWeaknesses)
            .Concat(aiStrengths)
            .Concat(contextItems)
            .Concat(verifiedErrorItem is null ? [] : new[] { verifiedErrorItem })
            .DistinctBy(i => i.AssessmentId)
            .ToList();

        var assessments = new List<AIAssessmentRef>();
        var evidence = new List<AIEvidenceItem>();

        if (analytics.AverageScoreOn10 is decimal avg)
        {
            var band = analytics.GradeBand ?? "Chưa xếp loại";
            var severity = MapPerformanceSeverity(band);
            var noStrength = profile.Strengths.Count == 0;
            var weakChapters = profile.FullAssessment
                .Where(i => IsNodeLevel(i, "CHAPTER")
                            && i.Status == AssessmentStatus.EVALUATED
                            && i.MasteryLabel == MasteryLabel.NEEDS_IMPROVEMENT)
                .OrderBy(i => i.TargetRef, StringComparer.OrdinalIgnoreCase)
                .ToList();
            var weakCognitive = cognitiveItems
                .Where(i => i.MasteryLabel == MasteryLabel.NEEDS_IMPROVEMENT)
                .OrderBy(i => i.AchievementRate ?? 1)
                .ToList();
            var cognitiveByStrength = cognitiveItems
                .OrderByDescending(i => i.AchievementRate ?? 0)
                .ThenBy(i => i.AssessmentId, StringComparer.OrdinalIgnoreCase)
                .ToList();
            var weaknessScope = weakChapters.Count >= BroadWeakChapterThreshold
                ? "BROAD"
                : weakChapters.Count > 0 || profile.Weaknesses.Count > 0
                    ? "FOCUSED"
                    : "NONE";

            var limitations = new List<string>();
            if (noStrength) limitations.Add("NO_STRENGTH_HIGHLIGHTS");
            if (severity is "CRITICAL" or "HIGH") limitations.Add($"SEVERITY:{severity}");
            limitations.Add($"WEAKNESS_SCOPE:{weaknessScope}");
            if (weakChapters.Count > 0)
            {
                limitations.Add(
                    "WEAK_CHAPTERS:" + string.Join(
                        " | ",
                        weakChapters.Select(c => StripMasterySuffix(c.DisplayLabel) ?? c.TargetRef)));
            }
            if (weakCognitive.Count > 0)
            {
                limitations.Add(
                    "WEAK_COGNITIVE:" + string.Join(
                        " | ",
                        weakCognitive.Select(c => StripMasterySuffix(c.DisplayLabel) ?? c.TargetRef)));
            }
            if (cognitiveByStrength.Count > 0)
            {
                limitations.Add(
                    "COGNITIVE_ORDER_STRONG_TO_WEAK:" + string.Join(
                        " | ",
                        cognitiveByStrength.Select(c => StripMasterySuffix(c.DisplayLabel) ?? c.TargetRef)));
                limitations.Add(
                    "COGNITIVE_STRONGEST:" + (StripMasterySuffix(cognitiveByStrength[0].DisplayLabel)
                                             ?? cognitiveByStrength[0].TargetRef));
                limitations.Add(
                    "COGNITIVE_WEAKEST:" + (StripMasterySuffix(cognitiveByStrength[^1].DisplayLabel)
                                           ?? cognitiveByStrength[^1].TargetRef));
                limitations.Add(
                    "COGNITIVE_LABELS:" + string.Join(
                        " | ",
                        cognitiveByStrength.Select(c =>
                            $"{StripMasterySuffix(c.DisplayLabel) ?? c.TargetRef}:{c.MasteryLabel}")));
            }

            const string perfEvidenceId = "E:PERFORMANCE:OVERALL";
            assessments.Add(new AIAssessmentRef(
                AssessmentId: "PERFORMANCE:OVERALL",
                DisplayLabel: BuildPerformanceDisplay(band, severity, weaknessScope),
                AchievementRate: (double)(avg / 10m),
                StatusLabel: band,
                Dimension: AssessmentDimension.PERFORMANCE.ToString(),
                Status: AssessmentStatus.EVALUATED.ToString(),
                Label: band,
                ReasonCodes:
                [
                    $"AVG_ON10:{avg:0.#}",
                    $"GRADE_BAND:{band}",
                    $"SEVERITY:{severity}",
                    $"WEAKNESS_SCOPE:{weaknessScope}",
                    $"WEAK_CHAPTER_COUNT:{weakChapters.Count}",
                    $"WEAK_COGNITIVE_COUNT:{weakCognitive.Count}",
                    profile.NeedsAttention ? "NEEDS_ATTENTION" : "NO_ATTENTION_FLAG",
                    noStrength ? "NO_STRENGTH_HIGHLIGHTS" : "HAS_STRENGTH_HIGHLIGHTS",
                    $"AI_PRIORITY_WEAK:{aiWeaknesses.Count}",
                    $"AI_PRIORITY_STRONG:{aiStrengths.Count}"
                ],
                Limitations: limitations,
                EvidenceIds: [perfEvidenceId]));

            evidence.Add(new AIEvidenceItem(
                EvidenceId: perfEvidenceId,
                Type: "PERFORMANCE_RESULT",
                Summary: "Kết quả tổng thể trong kỳ",
                AchievementRate: (double)(avg / 10m),
                QuestionCount: analytics.Completion.TotalQuestionCount,
                AssignmentCount: analytics.Completion.GradedAssignmentCount,
                SourceRefs: []));
        }

        static AIAssessmentRef WithOverviewEvidence(AssessmentItem item)
        {
            var mapped = ToAIRef(item);
            return mapped with { EvidenceIds = [$"E:{item.AssessmentId}"] };
        }

        assessments.AddRange(priorityItems.Select(WithOverviewEvidence));
        evidence.AddRange(BuildAggregateEvidence(priorityItems));

        // Annotate PERFORMANCE with knowledge foci that rest on a single assignment.
        var limitedFocus = priorityItems
            .Where(i => i.Dimension == AssessmentDimension.KNOWLEDGE
                        && i.Limitations.Any(l =>
                            l.Equals("SINGLE_ASSIGNMENT", StringComparison.OrdinalIgnoreCase)))
            .Select(i => StripMasterySuffix(i.DisplayLabel) ?? i.TargetRef)
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (limitedFocus.Count > 0)
        {
            var perfIdx = assessments.FindIndex(a => a.AssessmentId == "PERFORMANCE:OVERALL");
            if (perfIdx >= 0)
            {
                var perf = assessments[perfIdx];
                var lims = perf.Limitations.ToList();
                lims.Add("LIMITED_EVIDENCE:" + string.Join(" | ", limitedFocus));
                assessments[perfIdx] = perf with { Limitations = lims };
            }
        }

        var forbidden = BuildForbiddenClaims(profile).ToList();
        forbidden.Add("ATTITUDE_FROM_ATTENDANCE");
        forbidden.Add("SOFTEN_WITH_ATTENDANCE");
        if (!profile.Weaknesses.Any())
        {
            forbidden.Add("INVENT_WEAKNESS");
        }
        if (verifiedErrorItem is null)
        {
            forbidden.Add("INVENT_TAXONOMY_ERRORS");
            forbidden.Add("NO_VERIFIED_ERRORS");
        }
        forbidden.Add("CAUSAL_MCQ_AS_TAXONOMY");

        var weakestCognitive = cognitiveItems
            .Where(i => i.MasteryLabel == MasteryLabel.NEEDS_IMPROVEMENT)
            .OrderBy(i => i.AchievementRate ?? 1.0)
            .Take(1);
        var reviewSource = aiWeaknesses
            .Concat(weakestCognitive)
            .DistinctBy(i => i.AssessmentId)
            .ToList();
        var reviewNames = BuildAiReviewTargets(profile, reviewSource);

        var constraints = new AIInsightConstraints(
            AllowedAssessmentRefs: assessments.Select(a => a.AssessmentId).Distinct().ToList(),
            AllowedRecommendationTargets: reviewNames,
            AllowedEvidenceIds: evidence.Select(e => e.EvidenceId).Distinct().ToList(),
            ForbiddenClaims: forbidden);

        return (assessments, evidence, constraints);
    }

    /// <summary>
    /// Dedicated pack for FE strength/weakness cards — only UI highlight rows.
    /// </summary>
    private static (IReadOnlyList<AIAssessmentRef>, IReadOnlyList<AIEvidenceItem>, AIInsightConstraints)
        BuildHighlightsContext(StudentAssessmentProfileV2 profile)
    {
        var strengthItems = ResolveHighlightItems(profile, profile.Strengths);
        var weaknessItems = ResolveHighlightItems(profile, profile.Weaknesses);
        var items = strengthItems
            .Concat(weaknessItems)
            .DistinctBy(i => i.AssessmentId)
            .ToList();

        var assessments = items.Select(ToAIRef).ToList();
        var evidence = BuildEvidenceFromItems(items);

        // Ensure at least one assessment so AI generator does not short-circuit.
        if (assessments.Count == 0)
        {
            assessments.Add(new AIAssessmentRef(
                AssessmentId: "HIGHLIGHTS:EMPTY",
                DisplayLabel: "Chưa có điểm mạnh/yếu",
                AchievementRate: null,
                StatusLabel: "INSUFFICIENT",
                Dimension: "OVERVIEW",
                Status: "INSUFFICIENT",
                Label: "INSUFFICIENT",
                ReasonCodes: ["NO_HIGHLIGHTS"],
                Limitations: ["NO_HIGHLIGHTS"],
                EvidenceIds: []));
        }

        var uiStrengths = BuildUiHighlights(profile, profile.Strengths, isStrength: true);
        var uiWeaknesses = BuildUiHighlights(profile, profile.Weaknesses, isStrength: false);

        var constraints = new AIInsightConstraints(
            AllowedAssessmentRefs: assessments.Select(a => a.AssessmentId).Distinct().ToList(),
            AllowedRecommendationTargets: [],
            AllowedEvidenceIds: evidence.Select(e => e.EvidenceId).Distinct().ToList(),
            ForbiddenClaims: ["EMOTION", "CAUSAL", "INVENT_STRENGTH", "INVENT_WEAKNESS"],
            UiStrengths: uiStrengths,
            UiWeaknesses: uiWeaknesses);

        return (assessments, evidence, constraints);
    }

    /// <summary>
    /// Same rows as FE overview cards (AssessmentV2Projection highlight topics).
    /// Kept canonical — not wire-aliased — so phrases match FE targetRef/assessmentId.
    /// </summary>
    private static IReadOnlyList<UiHighlightRef> BuildUiHighlights(
        StudentAssessmentProfileV2 profile,
        IReadOnlyList<HighlightItem> highlights,
        bool isStrength)
    {
        var rows = new List<UiHighlightRef>();
        foreach (var highlight in highlights)
        {
            var item = profile.FullAssessment
                .FirstOrDefault(a => a.AssessmentId == highlight.AssessmentRef);
            if (item is null)
            {
                continue;
            }

            rows.Add(new UiHighlightRef(
                AssessmentId: item.AssessmentId,
                TargetRef: item.TargetRef,
                DisplayName: ResolveUiHighlightDisplayName(item, isStrength, profile.FullAssessment),
                Dimension: item.Dimension.ToString()));
        }

        return rows;
    }

    private static string ResolveUiHighlightDisplayName(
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

    /// <summary>
    /// Knowledge/lesson/chapter priorities only — cognitive is attached separately for tư duy narrative.
    /// </summary>
    private static IReadOnlyList<AssessmentItem> SelectAiOverviewWeaknesses(StudentAssessmentProfileV2 profile)
    {
        return ResolveHighlightItems(profile, profile.Weaknesses)
            .Where(i => i.Dimension != AssessmentDimension.COGNITIVE)
            .OrderBy(i => i.AchievementRate ?? 1.0)
            .ThenBy(AiSpecificityRank)
            .ThenByDescending(i => i.QuestionCount ?? 0)
            .ThenBy(i => i.AssessmentId, StringComparer.OrdinalIgnoreCase)
            .Take(MaxAiOverviewWeaknesses)
            .ToList();
    }

    private static IReadOnlyList<AssessmentItem> SelectAiOverviewStrengths(
        StudentAssessmentProfileV2 profile,
        string? gradeBand)
    {
        // Critical/low bands: do not spend overview tokens on a strength when none are solid.
        if (profile.Strengths.Count == 0) return [];
        if (gradeBand is "Kém" or "Trung bình") return [];

        return ResolveHighlightItems(profile, profile.Strengths)
            .OrderByDescending(i => i.AchievementRate ?? 0)
            .ThenBy(AiSpecificityRank)
            .ThenByDescending(i => i.QuestionCount ?? 0)
            .ThenBy(i => i.AssessmentId, StringComparer.OrdinalIgnoreCase)
            .Take(MaxAiOverviewStrengths)
            .ToList();
    }

    private static IReadOnlyList<AssessmentItem> ResolveHighlightItems(
        StudentAssessmentProfileV2 profile,
        IReadOnlyList<HighlightItem> highlights) =>
        highlights
            .Select(h => profile.FullAssessment.FirstOrDefault(a => a.AssessmentId == h.AssessmentRef))
            .Where(a => a is not null)
            .Cast<AssessmentItem>()
            .ToList();

    /// <summary>Lower = more actionable for a short overview sentence.</summary>
    private static int AiSpecificityRank(AssessmentItem item)
    {
        if (item.Dimension == AssessmentDimension.COGNITIVE) return 1;
        if (IsNodeLevel(item, "KNOWLEDGE")) return 0;
        if (IsNodeLevel(item, "LESSON")) return 2;
        if (IsNodeLevel(item, "CHAPTER")) return 3;
        return 4;
    }

    private static IReadOnlyList<string> BuildAiReviewTargets(
        StudentAssessmentProfileV2 profile,
        IReadOnlyList<AssessmentItem> aiWeaknesses)
    {
        var names = new List<string>();

        foreach (var weak in aiWeaknesses)
        {
            if (weak.Dimension == AssessmentDimension.COGNITIVE)
            {
                var cogName = StripMasterySuffix(weak.DisplayLabel) ?? weak.TargetRef;
                if (!string.IsNullOrWhiteSpace(cogName)) names.Add(cogName);
                continue;
            }

            if (IsNodeLevel(weak, "KNOWLEDGE"))
            {
                var kName = StripMasterySuffix(weak.DisplayLabel) ?? weak.TargetRef;
                if (!string.IsNullOrWhiteSpace(kName)) names.Add(kName);
                continue;
            }

            // Chapter/Lesson weakness → attach concrete Knowledge children to ôn.
            var children = profile.FullAssessment
                .Where(i => IsNodeLevel(i, "KNOWLEDGE")
                            && i.Status == AssessmentStatus.EVALUATED
                            && i.MasteryLabel == MasteryLabel.NEEDS_IMPROVEMENT
                            && IsDescendantKey(i.TargetRef, weak.TargetRef))
                .OrderBy(i => i.AchievementRate ?? 1.0)
                .ThenByDescending(i => i.QuestionCount ?? 0)
                .Take(2)
                .Select(i => StripMasterySuffix(i.DisplayLabel) ?? i.TargetRef)
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .ToList();

            if (children.Count > 0)
            {
                names.AddRange(children!);
            }
            else
            {
                var parentName = StripMasterySuffix(weak.DisplayLabel) ?? weak.TargetRef;
                if (!string.IsNullOrWhiteSpace(parentName)) names.Add(parentName);
            }
        }

        // Fill remaining slots from global review priorities (knowledge keys).
        if (names.Count < MaxAiReviewTargets)
        {
            foreach (var r in profile.ReviewPriorities)
            {
                var n = ResolveAssessmentName(profile, r.TargetRef);
                if (!string.IsNullOrWhiteSpace(n)) names.Add(n);
                if (names.Count >= MaxAiReviewTargets) break;
            }
        }

        return names
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(MaxAiReviewTargets)
            .ToList();
    }

    private static bool IsNodeLevel(AssessmentItem item, string level)
    {
        var colon = item.AssessmentId.IndexOf(':');
        if (colon <= 0) return false;
        return item.AssessmentId.AsSpan(0, colon).Equals(level, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsDescendantKey(string childKey, string parentKey) =>
        childKey.StartsWith(parentKey + ".", StringComparison.OrdinalIgnoreCase);

    private static IReadOnlyList<AIEvidenceItem> BuildAggregateEvidence(IReadOnlyList<AssessmentItem> items)
    {
        return items
            .Select(item => new AIEvidenceItem(
                EvidenceId: $"E:{item.AssessmentId}",
                Type: item.Dimension switch
                {
                    AssessmentDimension.KNOWLEDGE => "KNOWLEDGE_RESULT",
                    AssessmentDimension.COGNITIVE => "COGNITIVE_RESULT",
                    AssessmentDimension.TREND => "TREND_RESULT",
                    AssessmentDimension.ATTENDANCE => "ATTENDANCE_RESULT",
                    AssessmentDimension.COMPLETION => "COMPLETION_RESULT",
                    _ => "ASSESSMENT_RESULT"
                },
                Summary: StripMasterySuffix(item.DisplayLabel) ?? item.TargetRef,
                EarnedScore: null,
                PossibleScore: null,
                AchievementRate: item.AchievementRate,
                QuestionCount: item.QuestionCount,
                AssignmentCount: null,
                SourceRefs: []))
            .DistinctBy(e => e.EvidenceId)
            .ToList();
    }

    private static string MapPerformanceSeverity(string band) => band switch
    {
        "Kém" => "CRITICAL",
        "Trung bình" => "HIGH",
        "Khá" => "MODERATE",
        "Giỏi" or "Xuất sắc" => "LOW",
        _ => "UNKNOWN"
    };

    /// <summary>
    /// Pedagogical opening hint for AI — severity + breadth, not an internal label dump.
    /// </summary>
    private static string BuildPerformanceDisplay(string band, string severity, string weaknessScope)
    {
        var broad = weaknessScope == "BROAD";
        return (band, severity, broad) switch
        {
            ("Kém", "CRITICAL", true) =>
                "Kết quả học tập yếu rõ trên nhiều chương; kiến thức nền còn nhiều lỗ hổng",
            ("Kém", "CRITICAL", false) =>
                "Kết quả học tập yếu rõ; kiến thức nền chưa vững",
            ("Kém", _, true) =>
                "Kết quả học tập còn yếu trên nhiều nội dung; kiến thức nền chưa vững",
            ("Kém", _, false) =>
                "Kết quả học tập còn yếu; kiến thức nền chưa vững",
            ("Trung bình", _, true) =>
                "Kết quả học tập còn hạn chế trên nhiều nội dung; cần củng cố thêm",
            ("Trung bình", _, false) =>
                "Kết quả học tập còn hạn chế; cần củng cố thêm",
            ("Khá", _, _) =>
                "Kết quả học tập khá; còn một số nội dung cần siết thêm",
            ("Giỏi", _, _) => "Kết quả học tập tốt",
            ("Xuất sắc", _, _) => "Kết quả học tập rất tốt",
            _ => $"Kết quả học tập thuộc mức {band}"
        };
    }

    private static string ResolveAssessmentName(StudentAssessmentProfileV2 profile, string refOrKey)
    {
        var item = profile.FullAssessment.FirstOrDefault(a =>
            a.AssessmentId == refOrKey
            || a.TargetRef == refOrKey
            || a.AssessmentId.EndsWith(":" + refOrKey, StringComparison.OrdinalIgnoreCase));
        return StripMasterySuffix(item?.DisplayLabel) ?? refOrKey;
    }

    private static (IReadOnlyList<AIAssessmentRef>, IReadOnlyList<AIEvidenceItem>, AIInsightConstraints)
        BuildKnowledgeContext(StudentAssessmentProfileV2 profile, string? targetRef)
    {
        var allKnowledge = profile.FullAssessment
            .Where(item => item.Dimension == AssessmentDimension.KNOWLEDGE)
            .ToList();

        var target = ResolveKnowledgeTarget(allKnowledge, targetRef);
        List<AssessmentItem> slice;
        if (target is null)
        {
            slice = allKnowledge;
        }
        else
        {
            // Tree slice: target + direct parent + descendants under target (not siblings).
            var parent = FindDirectKnowledgeParent(allKnowledge, target);
            var descendants = allKnowledge
                .Where(item => IsDescendantKey(item.TargetRef, target.TargetRef))
                .ToList();
            slice = new List<AssessmentItem> { target };
            if (parent is not null)
            {
                slice.Add(parent);
            }
            slice.AddRange(descendants);
            slice = slice.DistinctBy(i => i.AssessmentId).ToList();
        }

        // Propagate SINGLE_ASSIGNMENT from ancestors onto descendants in the slice.
        var singleAssignmentKeys = slice
            .Where(i => i.Limitations.Any(l =>
                l.Equals("SINGLE_ASSIGNMENT", StringComparison.OrdinalIgnoreCase)))
            .Select(i => i.TargetRef)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var assessments = slice.Select(item =>
        {
            var mapped = ToAIRefWithoutRates(item);
            var lims = mapped.Limitations
                .Where(l => !l.StartsWith("evidenceConfidence:", StringComparison.OrdinalIgnoreCase))
                .ToList();
            var inheritsSingle = singleAssignmentKeys.Any(k =>
                item.TargetRef.Equals(k, StringComparison.OrdinalIgnoreCase)
                || IsDescendantKey(item.TargetRef, k));
            if (inheritsSingle
                && !lims.Any(l => l.Equals("SINGLE_ASSIGNMENT", StringComparison.OrdinalIgnoreCase)))
            {
                lims.Add("SINGLE_ASSIGNMENT");
            }
            if (lims.Any(l => l.Equals("SINGLE_ASSIGNMENT", StringComparison.OrdinalIgnoreCase)
                              || l.Equals("BELOW_MIN_QUESTION_COUNT", StringComparison.OrdinalIgnoreCase))
                && !lims.Any(l => l.Equals("LIMITED_EVIDENCE", StringComparison.OrdinalIgnoreCase)))
            {
                lims.Add("LIMITED_EVIDENCE");
            }

            var reasons = mapped.ReasonCodes
                .Where(r => !r.StartsWith("ACHIEVEMENT_RATE", StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (target is not null
                && item.AssessmentId.Equals(target.AssessmentId, StringComparison.OrdinalIgnoreCase)
                && !reasons.Contains("PRIMARY_TARGET", StringComparer.OrdinalIgnoreCase))
            {
                reasons.Insert(0, "PRIMARY_TARGET");
            }

            // Role / comparison codes for AI tree packing (no numeric rates).
            if (target is not null)
            {
                if (item.AssessmentId.Equals(target.AssessmentId, StringComparison.OrdinalIgnoreCase))
                {
                    reasons.Add("TREE_ROLE:TARGET");
                }
                else if (parentMatches(item, target))
                {
                    reasons.Add("TREE_ROLE:PARENT");
                    reasons.Add("VS_TARGET:PARENT");
                }
                else if (IsDescendantKey(item.TargetRef, target.TargetRef))
                {
                    reasons.Add("TREE_ROLE:CHILD");
                    reasons.Add($"VS_TARGET:{CompareMasteryVsTarget(item.MasteryLabel, target.MasteryLabel)}");
                }

                var level = ResolveKnowledgeLevel(item);
                if (!string.IsNullOrEmpty(level))
                {
                    reasons.Add($"TREE_LEVEL:{level}");
                }

                // Survives A1/E1 wire aliasing — AI pack needs the curriculum key to nest the tree.
                if (!string.IsNullOrWhiteSpace(item.TargetRef))
                {
                    reasons.Add($"TREE_NODE_REF:{item.TargetRef}");
                }
            }

            var enoughData = !lims.Any(l =>
                l.Equals("SINGLE_ASSIGNMENT", StringComparison.OrdinalIgnoreCase)
                || l.Equals("LIMITED_EVIDENCE", StringComparison.OrdinalIgnoreCase)
                || l.Equals("BELOW_MIN_QUESTION_COUNT", StringComparison.OrdinalIgnoreCase));
            if (!enoughData)
            {
                reasons.Add("ENOUGH_DATA:false");
            }
            else
            {
                reasons.Add("ENOUGH_DATA:true");
            }

            return mapped with { Limitations = lims, ReasonCodes = reasons };
        }).ToList();

        bool parentMatches(AssessmentItem item, AssessmentItem tgt)
        {
            var p = FindDirectKnowledgeParent(allKnowledge, tgt);
            return p is not null
                   && p.AssessmentId.Equals(item.AssessmentId, StringComparison.OrdinalIgnoreCase);
        }

        var evidence = BuildEvidenceFromItems(slice)
            .Select(e => e with { AchievementRate = null, QuestionCount = null, AssignmentCount = null })
            .ToList();

        var verifiedError = profile.FullAssessment
            .FirstOrDefault(i => i.Dimension == AssessmentDimension.ERROR
                                 && i.Status == AssessmentStatus.EVALUATED);
        if (verifiedError is not null)
        {
            assessments.Add(ToAIRefWithoutRates(verifiedError));
            evidence.AddRange(
                BuildEvidenceFromItems([verifiedError])
                    .Select(e => e with { AchievementRate = null, QuestionCount = null }));
        }

        var forbidden = BuildForbiddenClaims(profile).ToList();
        if (verifiedError is null)
        {
            forbidden.Add("INVENT_TAXONOMY_ERRORS");
            forbidden.Add("NO_VERIFIED_ERRORS");
        }
        forbidden.Add("CAUSAL_MCQ_AS_TAXONOMY");

        // Prefer leaf (KNOWLEDGE) display names for concrete consolidation hints.
        var recTargets = slice
            .Where(i => IsNodeLevel(i, "KNOWLEDGE"))
            .Select(i => StripMasterySuffix(i.DisplayLabel) ?? i.TargetRef)
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(5)
            .ToList();
        if (recTargets.Count == 0)
        {
            recTargets = slice
                .Select(i => StripMasterySuffix(i.DisplayLabel) ?? i.TargetRef)
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(3)
                .ToList()!;
        }

        var constraints = new AIInsightConstraints(
            AllowedAssessmentRefs: assessments.Select(a => a.AssessmentId).ToList(),
            AllowedRecommendationTargets: recTargets!,
            AllowedEvidenceIds: evidence.Select(e => e.EvidenceId).ToList(),
            ForbiddenClaims: forbidden);

        return (assessments, evidence, constraints);
    }

    private static AssessmentItem? ResolveKnowledgeTarget(
        IReadOnlyList<AssessmentItem> allKnowledge,
        string? targetRef)
    {
        if (string.IsNullOrWhiteSpace(targetRef))
        {
            return null;
        }

        return allKnowledge.FirstOrDefault(item =>
                   item.TargetRef.Equals(targetRef, StringComparison.OrdinalIgnoreCase)
                   || item.AssessmentId.Equals(targetRef, StringComparison.OrdinalIgnoreCase)
                   || item.AssessmentId.EndsWith(":" + targetRef, StringComparison.OrdinalIgnoreCase))
               ?? allKnowledge.FirstOrDefault(item =>
                   item.AssessmentId.Contains(targetRef, StringComparison.OrdinalIgnoreCase));
    }

    private static AssessmentItem? FindDirectKnowledgeParent(
        IReadOnlyList<AssessmentItem> allKnowledge,
        AssessmentItem child)
    {
        // Prefer longest ancestor key that exists in the pack.
        return allKnowledge
            .Where(item =>
                !item.AssessmentId.Equals(child.AssessmentId, StringComparison.OrdinalIgnoreCase)
                && IsDescendantKey(child.TargetRef, item.TargetRef))
            .OrderByDescending(item => item.TargetRef.Length)
            .FirstOrDefault();
    }

    private static string ResolveKnowledgeLevel(AssessmentItem item)
    {
        if (IsNodeLevel(item, "CHAPTER")) return "CHAPTER";
        if (IsNodeLevel(item, "LESSON")) return "LESSON";
        if (IsNodeLevel(item, "KNOWLEDGE")) return "KNOWLEDGE";
        return "";
    }

    private static string CompareMasteryVsTarget(MasteryLabel? child, MasteryLabel? target)
    {
        var c = MasteryRank(child);
        var t = MasteryRank(target);
        if (c > t) return "HIGHER";
        if (c < t) return "LOWER";
        return "SAME";
    }

    private static int MasteryRank(MasteryLabel? label) => label switch
    {
        MasteryLabel.GOOD => 3,
        MasteryLabel.PARTIAL => 2,
        MasteryLabel.NEEDS_IMPROVEMENT => 1,
        _ => 0
    };

    private static AIAssessmentRef ToAIRefWithoutRates(AssessmentItem item)
    {
        var mapped = ToAIRef(item);
        var reasons = mapped.ReasonCodes
            .Where(r => !r.StartsWith("ACHIEVEMENT_RATE", StringComparison.OrdinalIgnoreCase))
            .ToList();
        return mapped with { ReasonCodes = reasons };
    }

    private static AIAssessmentRef ToAIRef(AssessmentItem item)
    {
        // Canonical short evidence id — never expand question UUIDs onto the AI pack.
        var evidenceIds = new List<string> { AggregateEvidenceId(item.AssessmentId) };

        return new AIAssessmentRef(
            AssessmentId: item.AssessmentId,
            DisplayLabel: StripMasterySuffix(item.DisplayLabel) ?? item.TargetRef,
            AchievementRate: item.AchievementRate,
            StatusLabel: item.Status == AssessmentStatus.EVALUATED
                ? item.MasteryLabel?.ToString()
                : item.Status.ToString(),
            Dimension: item.Dimension.ToString(),
            Status: item.Status.ToString(),
            Label: item.MasteryLabel?.ToString()
                ?? item.TrendStatus?.ToString()
                ?? item.Status.ToString(),
            ReasonCodes: item.ReasonCodes.ToList(),
            Limitations: item.Limitations.ToList(),
            EvidenceIds: evidenceIds);
    }

    private static string AggregateEvidenceId(string assessmentId) => $"E:{assessmentId}";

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

    private static IReadOnlyList<AIEvidenceItem> BuildEvidenceFromItems(IReadOnlyList<AssessmentItem> items)
    {
        // Aggregate-only: question UUIDs stay in Backend evidenceRefs, never on the AI wire.
        return items
            .Select(item => new AIEvidenceItem(
                EvidenceId: AggregateEvidenceId(item.AssessmentId),
                Type: item.Dimension.ToString(),
                Summary: StripMasterySuffix(item.DisplayLabel) ?? item.TargetRef,
                EarnedScore: null,
                PossibleScore: null,
                AchievementRate: item.AchievementRate,
                QuestionCount: item.QuestionCount,
                AssignmentCount: null,
                SourceRefs: []))
            .DistinctBy(e => e.EvidenceId)
            .Take(50)
            .ToList();
    }

    private static IReadOnlyList<string> BuildForbiddenClaims(StudentAssessmentProfileV2 profile)
    {
        var forbidden = new List<string> { "EMOTION", "CAUSAL" };
        var trendItem = profile.FullAssessment
            .FirstOrDefault(i => i.Dimension == AssessmentDimension.TREND);
        if (trendItem?.ComparabilityStatus != ComparabilityStatus.STRUCTURALLY_COMPARABLE)
        {
            forbidden.Add("NOT_COMPARABLE_AS_ABILITY");
        }
        return forbidden;
    }
}

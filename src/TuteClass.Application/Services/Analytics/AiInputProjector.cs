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
    private const string SchemaVersion = "2.4";
    private const string PolicyVersion = "1.0";
    // Bump when AI chat model / prompt packaging changes so insight cache misses.
    private const string GenerationConfigVersionBase = "3.0";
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
            AIInsightScope.COGNITIVE => BuildCognitiveContext(profile, targetRef),
            AIInsightScope.ASSIGNMENT => BuildAssignmentContext(profile, analytics, targetRef),
            AIInsightScope.ERROR_PATTERN => BuildErrorContext(profile),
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
                request.Context.ToUtcExclusive,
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
            forbiddenClaims = request.Constraints.ForbiddenClaims.OrderBy(c => c).ToList()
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

        var priorityItems = cognitiveItems
            .Concat(aiWeaknesses)
            .Concat(aiStrengths)
            .Concat(contextItems)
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

        List<AssessmentItem> knowledgeItems;
        if (string.IsNullOrWhiteSpace(targetRef))
        {
            knowledgeItems = allKnowledge;
        }
        else
        {
            // Primary node + ancestors/children so drill-down has curriculum context (§6.3).
            var primaryKeys = allKnowledge
                .Where(item =>
                    item.TargetRef.Equals(targetRef, StringComparison.OrdinalIgnoreCase)
                    || item.AssessmentId.Contains(targetRef, StringComparison.OrdinalIgnoreCase))
                .Select(item => item.TargetRef)
                .Append(targetRef)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            knowledgeItems = allKnowledge
                .Where(item => primaryKeys.Any(k =>
                    item.TargetRef.Equals(k, StringComparison.OrdinalIgnoreCase)
                    || IsDescendantKey(item.TargetRef, k)
                    || IsDescendantKey(k, item.TargetRef)))
                .DistinctBy(item => item.AssessmentId)
                .ToList();
        }

        var assessments = knowledgeItems.Select(item =>
        {
            var mapped = ToAIRef(item);
            if (item.Limitations.Any(l =>
                    l.Equals("SINGLE_ASSIGNMENT", StringComparison.OrdinalIgnoreCase)))
            {
                var lims = mapped.Limitations.ToList();
                if (!lims.Any(l => l.StartsWith("LIMITED_EVIDENCE", StringComparison.OrdinalIgnoreCase)))
                {
                    lims.Add("LIMITED_EVIDENCE");
                }
                lims.Add("evidenceConfidence:LIMITED");
                return mapped with { Limitations = lims };
            }
            return mapped;
        }).ToList();
        var evidence = BuildEvidenceFromItems(knowledgeItems);

        var constraints = new AIInsightConstraints(
            AllowedAssessmentRefs: assessments.Select(a => a.AssessmentId).ToList(),
            AllowedRecommendationTargets: assessments
                .Select(a => a.DisplayLabel)
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .Take(3)
                .ToList()!,
            AllowedEvidenceIds: evidence.Select(e => e.EvidenceId).ToList(),
            ForbiddenClaims: BuildForbiddenClaims(profile));

        return (assessments, evidence, constraints);
    }

    private static (IReadOnlyList<AIAssessmentRef>, IReadOnlyList<AIEvidenceItem>, AIInsightConstraints)
        BuildCognitiveContext(StudentAssessmentProfileV2 profile, string? targetRef = null)
    {
        var allCognitive = profile.FullAssessment
            .Where(item => item.Dimension == AssessmentDimension.COGNITIVE)
            .ToList();

        AssessmentItem? primaryItem = null;
        if (!string.IsNullOrWhiteSpace(targetRef))
        {
            primaryItem = allCognitive.FirstOrDefault(item =>
                item.TargetRef.Equals(targetRef, StringComparison.OrdinalIgnoreCase)
                || item.AssessmentId.EndsWith(":" + targetRef, StringComparison.OrdinalIgnoreCase)
                || item.AssessmentId.Equals(targetRef, StringComparison.OrdinalIgnoreCase));
        }

        primaryItem ??= allCognitive.FirstOrDefault();
        if (primaryItem is null)
        {
            return ([], [], new AIInsightConstraints(
                [], [], [],
                [..BuildForbiddenClaims(profile), "CAUSAL_COGNITIVE", "NO_COGNITIVE_TARGET"]));
        }

        // Wire only the target assessment — siblings go into comparison codes, not as extra AI targets.
        var siblings = allCognitive
            .Where(item => item.AssessmentId != primaryItem.AssessmentId)
            .OrderByDescending(item => item.AchievementRate ?? -1)
            .ThenBy(item => item.AssessmentId, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var mapped = ToAIRef(primaryItem);
        var codes = mapped.ReasonCodes.ToList();
        if (!codes.Contains("PRIMARY_TARGET"))
        {
            codes.Insert(0, "PRIMARY_TARGET");
        }

        var lims = mapped.Limitations.ToList();
        lims.Add("ALLOW_RELATIVE_COMPARE:true");
        if (siblings.Count > 0)
        {
            var ordered = new[] { primaryItem }.Concat(siblings)
                .OrderByDescending(i => i.AchievementRate ?? -1)
                .ThenBy(i => i.AssessmentId, StringComparer.OrdinalIgnoreCase)
                .ToList();
            lims.Add(
                "COGNITIVE_ORDER_STRONG_TO_WEAK:" + string.Join(
                    " | ",
                    ordered.Select(i => StripMasterySuffix(i.DisplayLabel) ?? i.TargetRef)));
            lims.Add(
                "COGNITIVE_STRONGEST:" + (StripMasterySuffix(ordered[0].DisplayLabel) ?? ordered[0].TargetRef));
            lims.Add(
                "COGNITIVE_WEAKEST:" + (StripMasterySuffix(ordered[^1].DisplayLabel) ?? ordered[^1].TargetRef));
            foreach (var sib in siblings)
            {
                var name = StripMasterySuffix(sib.DisplayLabel) ?? sib.TargetRef;
                var label = sib.MasteryLabel?.ToString() ?? sib.Status.ToString();
                lims.Add($"COGNITIVE_SIBLING:{name}:{label}");
            }
        }

        var assessments = new List<AIAssessmentRef>
        {
            mapped with { ReasonCodes = codes, Limitations = lims }
        };
        var evidence = BuildEvidenceFromItems([primaryItem]);
        var primaryName = StripMasterySuffix(primaryItem.DisplayLabel) ?? primaryItem.TargetRef;

        var constraints = new AIInsightConstraints(
            AllowedAssessmentRefs: assessments.Select(a => a.AssessmentId).ToList(),
            AllowedRecommendationTargets: string.IsNullOrWhiteSpace(primaryName) ? [] : [primaryName],
            AllowedEvidenceIds: evidence.Select(e => e.EvidenceId).ToList(),
            ForbiddenClaims: [..BuildForbiddenClaims(profile), "CAUSAL_COGNITIVE"]);

        return (assessments, evidence, constraints);
    }

    private static (IReadOnlyList<AIAssessmentRef>, IReadOnlyList<AIEvidenceItem>, AIInsightConstraints)
        BuildAssignmentContext(
            StudentAssessmentProfileV2 profile,
            StudentAnalyticalProfile analytics,
            string? targetRef)
    {
        Guid? assignmentId = null;
        if (Guid.TryParse(targetRef, out var parsed))
        {
            assignmentId = parsed;
        }

        var point = analytics.ScoreSeries
            .Where(p => assignmentId is null || p.AssignmentId == assignmentId)
            .OrderByDescending(p => p.SubmittedAt)
            .FirstOrDefault();

        if (point is null)
        {
            return ([], [], new AIInsightConstraints(
                [], [], [],
                ["NO_ASSIGNMENT_DATA", ..BuildForbiddenClaims(profile)]));
        }

        var prior = analytics.ScoreSeries
            .Where(p => p.SubmittedAt < point.SubmittedAt)
            .OrderByDescending(p => p.SubmittedAt)
            .FirstOrDefault();

        var assessmentId = $"ASSIGNMENT:{point.AssignmentId}";
        var delta = prior is null ? (decimal?)null : point.ScoreOn10 - prior.ScoreOn10;
        var statusLabel = delta is null ? "SCORE"
            : delta >= 0.3m ? "SCORE_UP"
            : delta <= -0.3m ? "SCORE_DOWN"
            : "SCORE_STABLE";

        // Assignment-level aggregate only — no per-question UUID evidence on the AI wire.
        var evidenceId = $"E:{assessmentId}";
        var assessments = new List<AIAssessmentRef>
        {
            new(
                AssessmentId: assessmentId,
                DisplayLabel: $"Bài {point.Title}: {point.ScoreOn10:0.#}/10",
                AchievementRate: (double)(point.ScoreOn10 / 10m),
                StatusLabel: statusLabel,
                Dimension: AssessmentDimension.COMPLETION.ToString(),
                Status: AssessmentStatus.EVALUATED.ToString(),
                Label: statusLabel,
                ReasonCodes: [$"SCORE:{point.ScoreOn10:0.#}"],
                Limitations: [],
                EvidenceIds: [evidenceId])
        };

        var evidence = new List<AIEvidenceItem>
        {
            new(
                EvidenceId: evidenceId,
                Type: "ASSIGNMENT",
                Summary: $"Điểm bài {point.ScoreOn10:0.#}/10",
                AchievementRate: (double)(point.ScoreOn10 / 10m),
                QuestionCount: null,
                SourceRefs: [])
        };

        var knowledgeWeak = profile.FullAssessment
            .Where(i => i.Dimension == AssessmentDimension.KNOWLEDGE
                        && i.MasteryLabel == MasteryLabel.NEEDS_IMPROVEMENT)
            .Select(i => i.AssessmentId)
            .ToList();

        var constraints = new AIInsightConstraints(
            AllowedAssessmentRefs: [assessmentId],
            AllowedRecommendationTargets: knowledgeWeak,
            AllowedEvidenceIds: evidence.Select(e => e.EvidenceId).ToList(),
            ForbiddenClaims: [..BuildForbiddenClaims(profile), "LONG_TERM_TREND_FROM_ONE_ASSIGNMENT"]);

        return (assessments, evidence, constraints);
    }

    private static (IReadOnlyList<AIAssessmentRef>, IReadOnlyList<AIEvidenceItem>, AIInsightConstraints)
        BuildErrorContext(StudentAssessmentProfileV2 profile)
    {
        var errorItem = profile.FullAssessment
            .FirstOrDefault(item => item.Dimension == AssessmentDimension.ERROR);

        if (errorItem == null || errorItem.Status == AssessmentStatus.INSUFFICIENT_DATA)
        {
            return ([], [], new AIInsightConstraints([], [], [],
                ["NO_VERIFIED_ERRORS", ..BuildForbiddenClaims(profile)]));
        }

        var assessments = new List<AIAssessmentRef> { ToAIRef(errorItem) };
        var evidence = BuildEvidenceFromItems([errorItem]);

        var constraints = new AIInsightConstraints(
            AllowedAssessmentRefs: [errorItem.AssessmentId],
            AllowedRecommendationTargets: [errorItem.AssessmentId],
            AllowedEvidenceIds: evidence.Select(e => e.EvidenceId).ToList(),
            ForbiddenClaims: [..BuildForbiddenClaims(profile), "CAUSAL_MCQ"]);

        return (assessments, evidence, constraints);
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

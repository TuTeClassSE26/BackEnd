using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TuteClass.Application.Services.Analytics.Models;

namespace TuteClass.Application.Services.Analytics;

/// <summary>
/// Tier 4: Projects StudentAssessmentProfileV2 to ScopedInsightRequest for AI.
/// Computes canonical SHA-256 hash.
/// </summary>
public sealed class AiInputProjector
{
    private const string SchemaVersion = "1.0";
    private const string PolicyVersion = "1.0";
    private const string GenerationConfigVersion = "1.0";

    public ScopedInsightRequest BuildRequest(
        StudentAssessmentProfileV2 profile,
        StudentAnalyticalProfile analytics,
        AIInsightScope scope,
        string? targetRef = null)
    {
        var (assessments, evidence, constraints) = scope switch
        {
            AIInsightScope.OVERVIEW => BuildOverviewContext(profile),
            AIInsightScope.KNOWLEDGE => BuildKnowledgeContext(profile, targetRef),
            AIInsightScope.COGNITIVE => BuildCognitiveContext(profile),
            AIInsightScope.ERROR_PATTERN => BuildErrorContext(profile),
            _ => BuildOverviewContext(profile)
        };

        return new ScopedInsightRequest(
            Scope: scope,
            TargetRef: targetRef,
            SchemaVersion: SchemaVersion,
            PolicyVersion: PolicyVersion,
            GenerationConfigVersion: GenerationConfigVersion,
            Assessments: assessments,
            Evidence: evidence,
            Constraints: constraints,
            StudentPronoun: "em");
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
            assessments = request.Assessments
                .OrderBy(a => a.AssessmentId)
                .Select(a => new { a.AssessmentId, a.StatusLabel, a.AchievementRate })
                .ToList(),
            evidenceIds = request.Evidence
                .Select(e => e.EvidenceId)
                .OrderBy(id => id)
                .ToList(),
            allowedRefs = request.Constraints.AllowedAssessmentRefs.OrderBy(r => r).ToList(),
            forbiddenClaims = request.Constraints.ForbiddenClaims.OrderBy(c => c).ToList()
        };
        var json = JsonSerializer.Serialize(canonical);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(json));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static (IReadOnlyList<AIAssessmentRef>, IReadOnlyList<AIEvidenceItem>, AIInsightConstraints)
        BuildOverviewContext(StudentAssessmentProfileV2 profile)
    {
        var highlightRefs = profile.Strengths
            .Concat(profile.Weaknesses)
            .Select(h => h.AssessmentRef)
            .ToHashSet();

        var assessments = profile.FullAssessment
            .Where(item => highlightRefs.Contains(item.AssessmentId)
                        || item.Dimension == AssessmentDimension.TREND
                        || item.Dimension == AssessmentDimension.ATTENDANCE)
            .Select(ToAIRef)
            .ToList();

        var evidence = BuildEvidenceFromItems(profile.FullAssessment
            .Where(item => highlightRefs.Contains(item.AssessmentId)).ToList());

        var constraints = new AIInsightConstraints(
            AllowedAssessmentRefs: assessments.Select(a => a.AssessmentId).ToList(),
            AllowedRecommendationTargets: profile.ReviewPriorities.Select(r => r.TargetRef).ToList(),
            AllowedEvidenceIds: evidence.Select(e => e.EvidenceId).ToList(),
            ForbiddenClaims: BuildForbiddenClaims(profile));

        return (assessments, evidence, constraints);
    }

    private static (IReadOnlyList<AIAssessmentRef>, IReadOnlyList<AIEvidenceItem>, AIInsightConstraints)
        BuildKnowledgeContext(StudentAssessmentProfileV2 profile, string? targetRef)
    {
        var knowledgeItems = profile.FullAssessment
            .Where(item => item.Dimension == AssessmentDimension.KNOWLEDGE
                        && (targetRef == null || item.TargetRef == targetRef
                            || item.AssessmentId.Contains(targetRef)))
            .ToList();

        var assessments = knowledgeItems.Select(ToAIRef).ToList();
        var evidence = BuildEvidenceFromItems(knowledgeItems);

        var constraints = new AIInsightConstraints(
            AllowedAssessmentRefs: assessments.Select(a => a.AssessmentId).ToList(),
            AllowedRecommendationTargets: assessments.Take(3).Select(a => a.AssessmentId).ToList(),
            AllowedEvidenceIds: evidence.Select(e => e.EvidenceId).ToList(),
            ForbiddenClaims: BuildForbiddenClaims(profile));

        return (assessments, evidence, constraints);
    }

    private static (IReadOnlyList<AIAssessmentRef>, IReadOnlyList<AIEvidenceItem>, AIInsightConstraints)
        BuildCognitiveContext(StudentAssessmentProfileV2 profile)
    {
        var cogItems = profile.FullAssessment
            .Where(item => item.Dimension == AssessmentDimension.COGNITIVE)
            .ToList();

        var assessments = cogItems.Select(ToAIRef).ToList();
        var evidence = BuildEvidenceFromItems(cogItems);

        var constraints = new AIInsightConstraints(
            AllowedAssessmentRefs: assessments.Select(a => a.AssessmentId).ToList(),
            AllowedRecommendationTargets: cogItems
                .Where(i => i.MasteryLabel == MasteryLabel.NEEDS_IMPROVEMENT)
                .Select(i => i.AssessmentId).ToList(),
            AllowedEvidenceIds: evidence.Select(e => e.EvidenceId).ToList(),
            ForbiddenClaims: [..BuildForbiddenClaims(profile), "CAUSAL_COGNITIVE"]);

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

    private static AIAssessmentRef ToAIRef(AssessmentItem item) => new(
        AssessmentId: item.AssessmentId,
        DisplayLabel: item.DisplayLabel ?? item.TargetRef,
        AchievementRate: item.AchievementRate,
        StatusLabel: item.Status == AssessmentStatus.EVALUATED
            ? item.MasteryLabel?.ToString()
            : item.Status.ToString());

    private static IReadOnlyList<AIEvidenceItem> BuildEvidenceFromItems(IReadOnlyList<AssessmentItem> items)
    {
        return items
            .SelectMany(item => item.EvidenceRefs.Select(eid => new AIEvidenceItem(
                EvidenceId: eid,
                Type: "QUESTION",
                Summary: $"Câu {eid.Split(':').ElementAtOrDefault(1) ?? eid}: {item.DisplayLabel}")))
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

using TuteClass.Application.Services.Analytics.Models;

namespace TuteClass.Application.Services.Analytics;

/// <summary>
/// Packs canonical assessment/evidence ids into short wire aliases (A1, E1)
/// for the AI call, then resolves AI response refs back to canonical ids.
/// </summary>
public sealed class AiWireAliasMapper
{
    public sealed record AliasMap(
        IReadOnlyDictionary<string, string> AssessmentAliasToCanonical,
        IReadOnlyDictionary<string, string> EvidenceAliasToCanonical);

    public (ScopedInsightRequest Packed, AliasMap Map) Pack(ScopedInsightRequest request)
    {
        var assessmentOrder = request.Assessments
            .Select(a => a.AssessmentId)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(id => id, StringComparer.Ordinal)
            .ToList();

        var evidenceOrder = request.Evidence
            .Select(e => e.EvidenceId)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(id => id, StringComparer.Ordinal)
            .ToList();

        var assessmentCanonicalToAlias = new Dictionary<string, string>(StringComparer.Ordinal);
        var assessmentAliasToCanonical = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 0; i < assessmentOrder.Count; i++)
        {
            var alias = $"A{i + 1}";
            assessmentCanonicalToAlias[assessmentOrder[i]] = alias;
            assessmentAliasToCanonical[alias] = assessmentOrder[i];
        }

        var evidenceCanonicalToAlias = new Dictionary<string, string>(StringComparer.Ordinal);
        var evidenceAliasToCanonical = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 0; i < evidenceOrder.Count; i++)
        {
            var alias = $"E{i + 1}";
            evidenceCanonicalToAlias[evidenceOrder[i]] = alias;
            evidenceAliasToCanonical[alias] = evidenceOrder[i];
        }

        string MapAssessment(string id) =>
            assessmentCanonicalToAlias.TryGetValue(id, out var alias) ? alias : id;

        string MapEvidence(string id) =>
            evidenceCanonicalToAlias.TryGetValue(id, out var alias) ? alias : id;

        var packedAssessments = request.Assessments
            .Select(a => a with
            {
                AssessmentId = MapAssessment(a.AssessmentId),
                EvidenceIds = a.EvidenceIds
                    .Where(evidenceCanonicalToAlias.ContainsKey)
                    .Select(MapEvidence)
                    .Distinct(StringComparer.Ordinal)
                    .ToList()
            })
            .ToList();

        var packedEvidence = request.Evidence
            .Select(e => e with
            {
                EvidenceId = MapEvidence(e.EvidenceId),
                SourceRefs = []
            })
            .ToList();

        var packedConstraints = request.Constraints with
        {
            AllowedAssessmentRefs = request.Constraints.AllowedAssessmentRefs
                .Select(MapAssessment)
                .Distinct(StringComparer.Ordinal)
                .ToList(),
            AllowedEvidenceIds = request.Constraints.AllowedEvidenceIds
                .Select(MapEvidence)
                .Distinct(StringComparer.Ordinal)
                .ToList()
            // AllowedRecommendationTargets stay as display names — not assessment ids.
        };

        var packedTargetRef = request.TargetRef;
        if (!string.IsNullOrWhiteSpace(packedTargetRef)
            && assessmentCanonicalToAlias.TryGetValue(packedTargetRef, out var targetAlias))
        {
            packedTargetRef = targetAlias;
        }

        var packed = request with
        {
            TargetRef = packedTargetRef,
            Assessments = packedAssessments,
            Evidence = packedEvidence,
            Constraints = packedConstraints
        };

        return (packed, new AliasMap(assessmentAliasToCanonical, evidenceAliasToCanonical));
    }

    public StructuredAIInsightsResult Resolve(StructuredAIInsightsResult result, AliasMap map)
    {
        string? ResolveAssessment(string? alias)
        {
            if (string.IsNullOrWhiteSpace(alias)) return alias;
            return map.AssessmentAliasToCanonical.TryGetValue(alias, out var canonical)
                ? canonical
                : null;
        }

        IReadOnlyList<string> ResolveEvidence(IReadOnlyList<string> aliases) =>
            aliases
                .Select(a => map.EvidenceAliasToCanonical.TryGetValue(a, out var canonical) ? canonical : null)
                .Where(id => id is not null)
                .Cast<string>()
                .Distinct(StringComparer.Ordinal)
                .ToList();

        var insights = result.Insights
            .Select(item => item with
            {
                AssessmentRef = ResolveAssessment(item.AssessmentRef),
                EvidenceIds = ResolveEvidence(item.EvidenceIds)
            })
            .ToList();

        var targetRef = result.TargetRef;
        if (!string.IsNullOrWhiteSpace(targetRef)
            && map.AssessmentAliasToCanonical.TryGetValue(targetRef, out var resolvedTarget))
        {
            targetRef = resolvedTarget;
        }

        return result with
        {
            TargetRef = targetRef,
            Insights = insights
        };
    }
}

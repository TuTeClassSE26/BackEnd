using TuteClass.Application.Services.Analytics;
using TuteClass.Application.Services.Analytics.Models;

namespace TuteClass.Application.UnitTests.Services.Analytics;

public sealed class AiWireAliasMapperTests
{
    private readonly AiWireAliasMapper _mapper = new();
    private readonly AiInputProjector _projector = new();

    [Fact]
    public void Pack_UsesShortAliases_AndOmitsQuestionUuids()
    {
        var (assessment, analytics) = BuildWithQuestionRefs();
        var canonical = _projector.BuildRequest(assessment, analytics, AIInsightScope.OVERVIEW);
        Assert.DoesNotContain(canonical.Evidence, e => e.EvidenceId.StartsWith("Q:", StringComparison.Ordinal));

        var (packed, map) = _mapper.Pack(canonical);

        Assert.All(packed.Assessments, a => Assert.Matches("^A\\d+$", a.AssessmentId));
        Assert.All(packed.Evidence, e => Assert.Matches("^E\\d+$", e.EvidenceId));
        Assert.All(packed.Constraints.AllowedAssessmentRefs, r => Assert.Matches("^A\\d+$", r));
        Assert.All(packed.Constraints.AllowedEvidenceIds, r => Assert.Matches("^E\\d+$", r));
        Assert.Equal(canonical.Assessments.Count, map.AssessmentAliasToCanonical.Count);
        Assert.Equal(canonical.Evidence.Count, map.EvidenceAliasToCanonical.Count);
    }

    [Fact]
    public void Resolve_RoundTripsAssessmentAndEvidenceAliases()
    {
        var (assessment, analytics) = BuildWithQuestionRefs();
        var canonical = _projector.BuildRequest(assessment, analytics, AIInsightScope.KNOWLEDGE, "K1");
        var (packed, map) = _mapper.Pack(canonical);

        var aliasAssessment = packed.Assessments[0].AssessmentId;
        var aliasEvidence = packed.Evidence[0].EvidenceId;
        var wireResult = new StructuredAIInsightsResult(
            Scope: AIInsightScope.KNOWLEDGE,
            TargetRef: aliasAssessment,
            Status: AIInsightStatus.READY,
            InputHash: "",
            GeneratedAt: DateTime.UtcNow,
            SchemaVersion: "2.4",
            PolicyVersion: "1.0",
            GenerationConfigVersion: "3.0",
            Insights:
            [
                new AIInsightItem(
                    InsightId: "INS-1",
                    AssessmentRef: aliasAssessment,
                    Type: "WEAKNESS",
                    Interpretation: "Em cần củng cố kiến thức này.",
                    Explanation: null,
                    EvidenceIds: [aliasEvidence, "E999"],
                    Recommendation: null,
                    Limitations: [])
            ],
            FallbackReason: null);

        var resolved = _mapper.Resolve(wireResult, map);

        Assert.Equal(canonical.Assessments[0].AssessmentId, resolved.TargetRef);
        Assert.Equal(canonical.Assessments[0].AssessmentId, resolved.Insights[0].AssessmentRef);
        Assert.Equal(
            [canonical.Evidence[0].EvidenceId],
            resolved.Insights[0].EvidenceIds);
        Assert.DoesNotContain("E999", resolved.Insights[0].EvidenceIds);
    }

    [Fact]
    public void Pack_IsDeterministic_ForSameCanonicalInput()
    {
        var (assessment, analytics) = BuildWithQuestionRefs();
        var canonical = _projector.BuildRequest(assessment, analytics, AIInsightScope.OVERVIEW);
        var (a, _) = _mapper.Pack(canonical);
        var (b, _) = _mapper.Pack(canonical);

        Assert.Equal(
            a.Assessments.Select(x => x.AssessmentId),
            b.Assessments.Select(x => x.AssessmentId));
        Assert.Equal(
            a.Evidence.Select(x => x.EvidenceId),
            b.Evidence.Select(x => x.EvidenceId));
    }

    private static (StudentAssessmentProfileV2, StudentAnalyticalProfile) BuildWithQuestionRefs()
    {
        var scope = new AssessmentScope(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, null);
        var qId = Guid.NewGuid();
        var aId = Guid.NewGuid();
        var item = new AssessmentItem(
            "KNOWLEDGE:K1", AssessmentDimension.KNOWLEDGE, "K1",
            AssessmentStatus.EVALUATED, MasteryLabel.NEEDS_IMPROVEMENT,
            null, null, 0.3, 3, "K1: Cần cải thiện",
            [$"Q:{qId}:A:{aId}"], ["ACHIEVEMENT_RATE:30%"], []);
        var assessment = new StudentAssessmentProfileV2(
            scope, true, ["LOW_ACADEMIC"], false,
            [item],
            [],
            [new HighlightItem(item.AssessmentId, "WEAKNESS", 1, item.ReasonCodes)],
            [new ReviewPriorityItem("K1", [item.AssessmentId], 1, "NEEDS_IMPROVEMENT")],
            "1.0");
        var analytics = new StudentAnalyticalProfile(
            scope, 4m, "Kém",
            [], [], [], [], false, null,
            new CompletionMetric(1, 1, 0, 3, 1),
            [],
            new ErrorSignalSummary(0, 0, [], [], false),
            new AttendanceMetric(0, 0, 1, false),
            []);
        return (assessment, analytics);
    }
}

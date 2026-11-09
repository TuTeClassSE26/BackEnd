using Microsoft.Extensions.Options;
using TuteClass.Application.Services.Analytics;
using TuteClass.Application.Services.Analytics.Models;

namespace TuteClass.Application.UnitTests.Services.Analytics;

public sealed class AssessmentPipelineCacheHashTests
{
    private readonly AiInputProjector _projector = new();

    [Fact]
    public void AS_C_01_SameCanonicalInput_SameHash()
    {
        var (assessment, analytics) = BuildMinimal();
        var a = _projector.BuildRequest(assessment, analytics, AIInsightScope.OVERVIEW);
        var b = _projector.BuildRequest(assessment, analytics, AIInsightScope.OVERVIEW);
        Assert.Equal(_projector.ComputeCanonicalHash(a), _projector.ComputeCanonicalHash(b));
    }

    [Fact]
    public void AS_C_03_GenerationConfigInHash_DifferentWhenRequestDiffersByScope()
    {
        var (assessment, analytics) = BuildMinimal();
        var overview = _projector.BuildRequest(assessment, analytics, AIInsightScope.OVERVIEW);
        var cognitive = _projector.BuildRequest(assessment, analytics, AIInsightScope.COGNITIVE);
        Assert.NotEqual(
            _projector.ComputeCanonicalHash(overview),
            _projector.ComputeCanonicalHash(cognitive));
    }

    [Fact]
    public void OverviewRequest_IncludesContextAndQuantitativeEvidence()
    {
        var (assessment, analytics) = BuildMinimal();
        var request = _projector.BuildRequest(assessment, analytics, AIInsightScope.OVERVIEW);

        Assert.Equal("2.4", request.SchemaVersion);
        Assert.Equal("3.0", request.GenerationConfigVersion);
        Assert.DoesNotContain(request.Assessments, a =>
            a.AssessmentId == "PERFORMANCE:OVERALL"
            && (a.DisplayLabel.Contains("(mức", StringComparison.Ordinal)
                || a.DisplayLabel.Contains("đủ điều kiện", StringComparison.Ordinal)));
        var perfMinimal = Assert.Single(request.Assessments, a => a.AssessmentId == "PERFORMANCE:OVERALL");
        Assert.Contains("WEAKNESS_SCOPE:FOCUSED", perfMinimal.ReasonCodes);
        Assert.Contains("SEVERITY:CRITICAL", perfMinimal.ReasonCodes);
        Assert.DoesNotContain("nhiều chương", perfMinimal.DisplayLabel, StringComparison.Ordinal);
        Assert.Contains("ATTITUDE_FROM_ATTENDANCE", request.Constraints.ForbiddenClaims);
        Assert.Contains("SOFTEN_WITH_ATTENDANCE", request.Constraints.ForbiddenClaims);
        Assert.Contains(request.Evidence, e => e.EvidenceId == "E:PERFORMANCE:OVERALL" && e.Type == "PERFORMANCE_RESULT");
        Assert.All(request.Evidence, e => Assert.StartsWith("E:", e.EvidenceId));
        Assert.DoesNotContain(request.Assessments, a => a.DisplayLabel.Contains("/10", StringComparison.Ordinal));
        Assert.Contains(request.Constraints.AllowedRecommendationTargets, t => !t.StartsWith("cd.", StringComparison.Ordinal));
        Assert.Equal(assessment.Scope.ClassId, request.Context.ClassId);
        Assert.Equal(assessment.Scope.StudentId, request.Context.StudentId);
        Assert.Equal(assessment.Scope.SubjectId, request.Context.SubjectId);
        Assert.Equal("vi-VN", request.Context.Locale);

        var assessmentRef = Assert.Single(request.Assessments, a => a.AssessmentId == "KNOWLEDGE:K1");
        Assert.Equal("KNOWLEDGE", assessmentRef.Dimension);
        Assert.Equal("NEEDS_IMPROVEMENT", assessmentRef.Label);
        Assert.Contains(request.Evidence, e => e.EvidenceId == "E:KNOWLEDGE:K1" && e.Type == "KNOWLEDGE_RESULT" && e.QuestionCount == 3);
        Assert.DoesNotContain(request.Evidence, e => e.EvidenceId.StartsWith("Q:", StringComparison.OrdinalIgnoreCase));
        Assert.All(request.Evidence, e => Assert.Empty(e.SourceRefs ?? []));
        Assert.DoesNotContain("INVENT_WEAKNESS", request.Constraints.ForbiddenClaims);
        // Knowledge/lesson priorities capped at 2; cognitive may add more NEEDS_IMPROVEMENT rows.
        Assert.True(request.Assessments.Count(a =>
            a.Label == "NEEDS_IMPROVEMENT"
            && !a.AssessmentId.StartsWith("COGNITIVE:", StringComparison.OrdinalIgnoreCase)) <= 2);
    }

    [Fact]
    public void OverviewRequest_AiPriorityBand_TakesAtMostTwoWeaknesses()
    {
        var scope = new AssessmentScope(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, null);
        AssessmentItem Item(string id, string key, double rate, int q) => new(
            id, AssessmentDimension.KNOWLEDGE, key,
            AssessmentStatus.EVALUATED, MasteryLabel.NEEDS_IMPROVEMENT,
            null, null, rate, q, $"{key}: Cần cải thiện",
            ["Q:1:A:1"], [$"ACHIEVEMENT_RATE:{rate:P0}"], []);

        var w1 = Item("CHAPTER:cd.ch01", "cd.ch01", 0.1, 10);
        var w2 = Item("CHAPTER:cd.ch02", "cd.ch02", 0.2, 8);
        var w3 = Item("CHAPTER:cd.ch03", "cd.ch03", 0.3, 6);
        var assessment = new StudentAssessmentProfileV2(
            scope, true, ["LOW_ACADEMIC"], false,
            [w1, w2, w3],
            [],
            [
                new HighlightItem(w1.AssessmentId, "WEAKNESS", 1, w1.ReasonCodes),
                new HighlightItem(w2.AssessmentId, "WEAKNESS", 2, w2.ReasonCodes),
                new HighlightItem(w3.AssessmentId, "WEAKNESS", 3, w3.ReasonCodes),
            ],
            [
                new ReviewPriorityItem("cd.ch01.b01.k01", [w1.AssessmentId], 1, "NEEDS_IMPROVEMENT"),
            ],
            "1.0");
        var analytics = new StudentAnalyticalProfile(
            scope, 4m, "Kém",
            [], [], [], [], false, null,
            new CompletionMetric(1, 1, 0, 20, 1),
            [],
            new ErrorSignalSummary(0, 0, [], [], false),
            new AttendanceMetric(0, 0, 1, false),
            []);

        var request = _projector.BuildRequest(assessment, analytics, AIInsightScope.OVERVIEW);
        var knowledgeWeakIds = request.Assessments
            .Where(a => a.Label == "NEEDS_IMPROVEMENT"
                        && !a.AssessmentId.StartsWith("COGNITIVE:", StringComparison.OrdinalIgnoreCase))
            .Select(a => a.AssessmentId)
            .ToList();
        Assert.Equal(2, knowledgeWeakIds.Count);
        Assert.Contains("CHAPTER:cd.ch01", knowledgeWeakIds); // lowest rate first
        Assert.Contains("CHAPTER:cd.ch02", knowledgeWeakIds);
        Assert.DoesNotContain("CHAPTER:cd.ch03", knowledgeWeakIds);
        Assert.DoesNotContain(request.Assessments, a => a.AssessmentId.StartsWith("COMPLETION:", StringComparison.Ordinal));

        var perf = Assert.Single(request.Assessments, a => a.AssessmentId == "PERFORMANCE:OVERALL");
        Assert.Contains("WEAKNESS_SCOPE:BROAD", perf.ReasonCodes);
        Assert.Contains("WEAK_CHAPTER_COUNT:3", perf.ReasonCodes);
        Assert.Contains("SEVERITY:CRITICAL", perf.ReasonCodes);
        Assert.Contains("nhiều chương", perf.DisplayLabel, StringComparison.Ordinal);
        Assert.Contains(perf.Limitations, l => l.StartsWith("WEAK_CHAPTERS:", StringComparison.Ordinal));
    }

    [Fact]
    public void OverviewRequest_WithoutWeaknesses_ForbidsInventWeakness()
    {
        var scope = new AssessmentScope(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, null);
        var item = new AssessmentItem(
            "KNOWLEDGE:K1", AssessmentDimension.KNOWLEDGE, "K1",
            AssessmentStatus.EVALUATED, MasteryLabel.GOOD,
            null, null, 0.9, 3, "K1: Tốt",
            ["Q:1:A:1"], ["ACHIEVEMENT_RATE:90%"], []);
        var assessment = new StudentAssessmentProfileV2(
            scope, false, [], false,
            [item],
            [new HighlightItem(item.AssessmentId, "STRENGTH", 1, item.ReasonCodes)],
            [],
            [],
            "1.0");
        var analytics = new StudentAnalyticalProfile(
            scope, 9m, "Giỏi",
            [], [], [], [], false, null,
            new CompletionMetric(1, 1, 0, 3, 1),
            [],
            new ErrorSignalSummary(0, 0, [], [], false),
            new AttendanceMetric(0, 0, 1, false),
            []);

        var request = _projector.BuildRequest(assessment, analytics, AIInsightScope.OVERVIEW);
        Assert.Contains("INVENT_WEAKNESS", request.Constraints.ForbiddenClaims);
    }

    [Fact]
    public void AssignmentScope_BuildsDedicatedContext()
    {
        var assignmentId = Guid.NewGuid();
        var scope = new AssessmentScope(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, null);
        var analytics = new StudentAnalyticalProfile(
            scope, 7m, "Khá",
            [], [], [],
            [], false, null,
            new CompletionMetric(1, 1, 0, 1, 1),
            [],
            new ErrorSignalSummary(0, 0, [], [], false),
            new AttendanceMetric(0, 0, 1, false),
            [new ScoreSeriesPointRecord(assignmentId, "KT1", DateTime.UtcNow, 7m)]);
        var assessment = new StudentAssessmentProfileV2(
            scope, false, [], false, [], [], [], [], "1.0");

        var request = _projector.BuildRequest(
            assessment, analytics, AIInsightScope.ASSIGNMENT, assignmentId.ToString());
        Assert.Contains(request.Assessments, a => a.AssessmentId.Contains(assignmentId.ToString()));
        Assert.Contains("LONG_TERM_TREND_FROM_ONE_ASSIGNMENT", request.Constraints.ForbiddenClaims);
    }

    [Fact]
    public void KnowledgeScope_IncludesAncestorAndChildNodes()
    {
        var scope = new AssessmentScope(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, null);
        AssessmentItem Item(string id, string key, string label) => new(
            id, AssessmentDimension.KNOWLEDGE, key,
            AssessmentStatus.EVALUATED, MasteryLabel.NEEDS_IMPROVEMENT,
            null, null, 0.3, 3, label,
            ["Q:1:A:1"], ["ACHIEVEMENT_RATE:30%"], []);

        var chapter = Item("CHAPTER:cd.ch01", "cd.ch01", "Chương 1: Cần cải thiện");
        var lesson = Item("LESSON:cd.ch01.b01", "cd.ch01.b01", "Bài 1: Cần cải thiện");
        var knowledge = Item("KNOWLEDGE:cd.ch01.b01.k01", "cd.ch01.b01.k01", "Kiến thức 1: Cần cải thiện");
        var other = Item("CHAPTER:cd.ch02", "cd.ch02", "Chương 2: Cần cải thiện");
        var assessment = new StudentAssessmentProfileV2(
            scope, true, ["LOW_ACADEMIC"], false,
            [chapter, lesson, knowledge, other],
            [], [], [], "1.0");
        var analytics = new StudentAnalyticalProfile(
            scope, 4m, "Kém",
            [], [], [], [], false, null,
            new CompletionMetric(1, 1, 0, 9, 1),
            [],
            new ErrorSignalSummary(0, 0, [], [], false),
            new AttendanceMetric(0, 0, 1, false),
            []);

        var request = _projector.BuildRequest(
            assessment, analytics, AIInsightScope.KNOWLEDGE, "cd.ch01.b01");
        Assert.Contains(request.Assessments, a => a.AssessmentId == chapter.AssessmentId);
        Assert.Contains(request.Assessments, a => a.AssessmentId == lesson.AssessmentId);
        Assert.Contains(request.Assessments, a => a.AssessmentId == knowledge.AssessmentId);
        Assert.DoesNotContain(request.Assessments, a => a.AssessmentId == other.AssessmentId);
    }

    [Fact]
    public void KnowledgeScope_MarksLimitedEvidence_ForSingleAssignment()
    {
        var scope = new AssessmentScope(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, null);
        var item = new AssessmentItem(
            "KNOWLEDGE:K1", AssessmentDimension.KNOWLEDGE, "K1",
            AssessmentStatus.EVALUATED, MasteryLabel.NEEDS_IMPROVEMENT,
            null, null, 0.3, 3, "K1: Cần cải thiện",
            ["Q:1:A:1"], ["ACHIEVEMENT_RATE:30%"], ["SINGLE_ASSIGNMENT"]);
        var assessment = new StudentAssessmentProfileV2(
            scope, true, ["LOW_ACADEMIC"], false,
            [item], [], [], [], "1.0");
        var analytics = new StudentAnalyticalProfile(
            scope, 4m, "Kém",
            [], [], [], [], false, null,
            new CompletionMetric(1, 1, 0, 3, 1),
            [],
            new ErrorSignalSummary(0, 0, [], [], false),
            new AttendanceMetric(0, 0, 1, false),
            []);

        var request = _projector.BuildRequest(assessment, analytics, AIInsightScope.KNOWLEDGE, "K1");
        var mapped = Assert.Single(request.Assessments);
        Assert.Contains(mapped.Limitations, l => l.StartsWith("LIMITED_EVIDENCE", StringComparison.Ordinal));
        Assert.Contains("evidenceConfidence:LIMITED", mapped.Limitations);
    }

    [Fact]
    public void Overview_ForbidsAbilityProgress_WhenTrendNotComparable()
    {
        var (assessment, analytics) = BuildMinimal();
        var trend = new AssessmentItem(
            "TREND:SUBJECT", AssessmentDimension.TREND, "SUBJECT",
            AssessmentStatus.EVALUATED, null,
            AssessmentTrendStatus.UP, ComparabilityStatus.NOT_COMPARABLE,
            null, null, "Điểm số gần đây tăng",
            [], ["DELTA_ON10:1.5", "COMPARABILITY:NOT_COMPARABLE"], ["NOT_STRUCTURALLY_COMPARABLE"]);
        assessment = assessment with
        {
            FullAssessment = assessment.FullAssessment.Append(trend).ToList()
        };

        var request = _projector.BuildRequest(assessment, analytics, AIInsightScope.OVERVIEW);
        Assert.Contains("NOT_COMPARABLE_AS_ABILITY", request.Constraints.ForbiddenClaims);
    }

    [Fact]
    public void GenerationConfigVersion_AppendsConfiguredModelId()
    {
        var projector = new AiInputProjector(Options.Create(new AssessmentPipelineOptions
        {
            InsightModelId = "gpt-4o-mini"
        }));
        var (assessment, analytics) = BuildMinimal();
        var request = projector.BuildRequest(assessment, analytics, AIInsightScope.OVERVIEW);
        Assert.Equal("3.0+gpt-4o-mini", request.GenerationConfigVersion);
    }

    [Fact]
    public void CognitiveScope_WiresOnlyPrimaryAssessment_WithSiblingComparisonCodes()
    {
        var scope = new AssessmentScope(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, null);
        AssessmentItem Cog(string bucket, string labelVn, MasteryLabel mastery, double rate) => new(
            $"COGNITIVE:{bucket}", AssessmentDimension.COGNITIVE, bucket,
            AssessmentStatus.EVALUATED, mastery,
            null, null, rate, 20, $"{labelVn}: Cần cải thiện",
            [], [$"ACHIEVEMENT_RATE:{rate:P0}"], []);

        var understand = Cog("UNDERSTAND", "Thông hiểu", MasteryLabel.NEEDS_IMPROVEMENT, 0.14);
        var recognize = Cog("RECOGNIZE", "Nhận biết", MasteryLabel.NEEDS_IMPROVEMENT, 0.55);
        var apply = Cog("APPLY", "Vận dụng", MasteryLabel.NEEDS_IMPROVEMENT, 0.20);
        var assessment = new StudentAssessmentProfileV2(
            scope, true, ["LOW_ACADEMIC"], false,
            [understand, recognize, apply],
            [], [], [], "1.0");
        var analytics = new StudentAnalyticalProfile(
            scope, 4m, "Kém",
            [], [], [], [], false, null,
            new CompletionMetric(1, 1, 0, 60, 3),
            [],
            new ErrorSignalSummary(0, 0, [], [], false),
            new AttendanceMetric(0, 0, 1, false),
            []);

        var request = _projector.BuildRequest(
            assessment, analytics, AIInsightScope.COGNITIVE, "UNDERSTAND");

        Assert.Single(request.Assessments);
        Assert.Equal("COGNITIVE:UNDERSTAND", request.Assessments[0].AssessmentId);
        Assert.Contains("PRIMARY_TARGET", request.Assessments[0].ReasonCodes);
        Assert.Contains(request.Assessments[0].Limitations, l => l.StartsWith("COGNITIVE_SIBLING:", StringComparison.Ordinal));
        Assert.Contains(request.Assessments[0].Limitations, l => l.StartsWith("COGNITIVE_STRONGEST:", StringComparison.Ordinal));
        Assert.Equal(["E:COGNITIVE:UNDERSTAND"], request.Constraints.AllowedEvidenceIds);
        Assert.Equal(["COGNITIVE:UNDERSTAND"], request.Constraints.AllowedAssessmentRefs);
    }

    private static (StudentAssessmentProfileV2, StudentAnalyticalProfile) BuildMinimal()
    {
        var scope = new AssessmentScope(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, null);
        var item = new AssessmentItem(
            "KNOWLEDGE:K1", AssessmentDimension.KNOWLEDGE, "K1",
            AssessmentStatus.EVALUATED, MasteryLabel.NEEDS_IMPROVEMENT,
            null, null, 0.3, 3, "K1: Cần cải thiện",
            ["Q:1:A:1"], ["ACHIEVEMENT_RATE:30%"], []);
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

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
        var knowledge = _projector.BuildRequest(assessment, analytics, AIInsightScope.KNOWLEDGE);
        Assert.NotEqual(
            _projector.ComputeCanonicalHash(overview),
            _projector.ComputeCanonicalHash(knowledge));
    }

    [Fact]
    public void OverviewRequest_IncludesContextAndQuantitativeEvidence()
    {
        var (assessment, analytics) = BuildMinimal();
        var request = _projector.BuildRequest(assessment, analytics, AIInsightScope.OVERVIEW);

        Assert.Equal("2.7", request.SchemaVersion);
        Assert.Equal("3.7", request.GenerationConfigVersion);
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
        // UI highlight lists live on HIGHLIGHTS scope, not OVERVIEW.
        Assert.Null(request.Constraints.UiStrengths);
        Assert.Null(request.Constraints.UiWeaknesses);
    }

    [Fact]
    public void HighlightsScope_ExposesUiStrengthsAndWeaknesses()
    {
        var (assessment, analytics) = BuildMinimal();
        var request = _projector.BuildRequest(assessment, analytics, AIInsightScope.HIGHLIGHTS);

        Assert.NotNull(request.Constraints.UiStrengths);
        Assert.NotNull(request.Constraints.UiWeaknesses);
        Assert.Contains(
            request.Constraints.UiWeaknesses!,
            h => h.AssessmentId == "KNOWLEDGE:K1" && h.DisplayName.Contains("K1", StringComparison.Ordinal));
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

        var target = Assert.Single(request.Assessments, a => a.AssessmentId == lesson.AssessmentId);
        Assert.Contains("PRIMARY_TARGET", target.ReasonCodes);
        Assert.Contains("TREE_ROLE:TARGET", target.ReasonCodes);
        Assert.Contains("TREE_LEVEL:LESSON", target.ReasonCodes);

        var parent = Assert.Single(request.Assessments, a => a.AssessmentId == chapter.AssessmentId);
        Assert.Contains("TREE_ROLE:PARENT", parent.ReasonCodes);
        Assert.Contains("VS_TARGET:PARENT", parent.ReasonCodes);

        var child = Assert.Single(request.Assessments, a => a.AssessmentId == knowledge.AssessmentId);
        Assert.Contains("TREE_ROLE:CHILD", child.ReasonCodes);
        Assert.Contains(child.ReasonCodes, r => r.StartsWith("VS_TARGET:", StringComparison.Ordinal));
        Assert.Contains("TREE_NODE_REF:cd.ch01.b01", target.ReasonCodes);
        Assert.Contains("TREE_NODE_REF:cd.ch01", parent.ReasonCodes);
        Assert.Contains("TREE_NODE_REF:cd.ch01.b01.k01", child.ReasonCodes);
        Assert.All(request.Evidence, e =>
        {
            Assert.Null(e.AchievementRate);
            Assert.Null(e.QuestionCount);
        });
    }

    [Fact]
    public void KnowledgeScope_PropagatesSingleAssignment_ToDescendants()
    {
        var scope = new AssessmentScope(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, null);
        AssessmentItem Item(string id, string key, string label, string[] lims) => new(
            id, AssessmentDimension.KNOWLEDGE, key,
            AssessmentStatus.EVALUATED, MasteryLabel.NEEDS_IMPROVEMENT,
            null, null, 0.4, 10, label,
            ["Q:1:A:1"], ["ACHIEVEMENT_RATE:40%"], lims);

        var chapter = Item("CHAPTER:cd.ch01", "cd.ch01", "Chương 1", ["SINGLE_ASSIGNMENT"]);
        var lesson = Item("LESSON:cd.ch01.b01", "cd.ch01.b01", "Bài 1", []);
        var leaf = Item("KNOWLEDGE:cd.ch01.b01.k01", "cd.ch01.b01.k01", "Yêu cầu 1", []);
        var assessment = new StudentAssessmentProfileV2(
            scope, true, ["LOW_ACADEMIC"], false,
            [chapter, lesson, leaf],
            [], [], [], "1.0");
        var analytics = new StudentAnalyticalProfile(
            scope, 4m, "Kém",
            [], [], [], [], false, null,
            new CompletionMetric(1, 1, 0, 10, 1),
            [],
            new ErrorSignalSummary(0, 0, [], [], false),
            new AttendanceMetric(0, 0, 1, false),
            []);

        var request = _projector.BuildRequest(
            assessment, analytics, AIInsightScope.KNOWLEDGE, "cd.ch01");
        foreach (var mapped in request.Assessments.Where(a => a.Dimension == "KNOWLEDGE"))
        {
            Assert.Contains(mapped.Limitations, l =>
                l.Equals("SINGLE_ASSIGNMENT", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(mapped.Limitations, l =>
                l.Equals("LIMITED_EVIDENCE", StringComparison.OrdinalIgnoreCase));
            Assert.Contains("ENOUGH_DATA:false", mapped.ReasonCodes);
            Assert.DoesNotContain(mapped.ReasonCodes, r =>
                r.StartsWith("ACHIEVEMENT_RATE", StringComparison.OrdinalIgnoreCase));
        }
        Assert.Contains(
            request.Constraints.AllowedRecommendationTargets,
            t => t.Contains("Yêu cầu 1", StringComparison.OrdinalIgnoreCase));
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
        Assert.Contains(mapped.Limitations, l => l.Equals("LIMITED_EVIDENCE", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(mapped.Limitations, l => l.StartsWith("evidenceConfidence:", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(mapped.ReasonCodes, r => r.StartsWith("ACHIEVEMENT_RATE", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("PRIMARY_TARGET", mapped.ReasonCodes);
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
        Assert.Equal("3.7+gpt-4o-mini", request.GenerationConfigVersion);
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

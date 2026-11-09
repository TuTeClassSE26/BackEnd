using TuteClass.Application.Services.Analytics;
using TuteClass.Application.Services.Analytics.Models;

namespace TuteClass.Application.UnitTests.Services.Analytics;

public sealed class AssessmentPipelineAnalyticsTests
{
    private readonly AssessmentDataNormalizer _normalizer = new();
    private readonly StudentAnalyticsCalculator _calculator = new();
    private readonly StudentAssessmentProcessor _processor = new();

    [Fact]
    public void AS_A_01_TwoQuestions_InsufficientMasteryLabel()
    {
        var (analytics, assessment) = BuildProfile(CreateKnowledgeQuestions("K01",
            (1m, 1m), (1m, 1m)));

        var item = assessment.FullAssessment.Single(i => i.TargetRef == "K01");
        Assert.Equal(1.0, analytics.KnowledgeMetrics.Single(m => m.NodeKey == "K01").AchievementRate);
        Assert.Equal(AssessmentStatus.INSUFFICIENT_DATA, item.Status);
        Assert.Null(item.MasteryLabel);
    }

    [Fact]
    public void AS_A_02_ThreeQuestions_49_99_NeedsImprovement()
    {
        var (_, assessment) = BuildProfile(CreateKnowledgeQuestions("K02",
            (0m, 1m), (0.4997m, 1m), (1m, 1m)));
        // 1.4997/3 ≈ 0.4999
        var item = assessment.FullAssessment.Single(i => i.TargetRef == "K02");
        Assert.Equal(AssessmentStatus.EVALUATED, item.Status);
        Assert.Equal(MasteryLabel.NEEDS_IMPROVEMENT, item.MasteryLabel);
    }

    [Fact]
    public void AS_A_03_Exactly60_Partial()
    {
        var (_, assessment) = BuildProfile(CreateKnowledgeQuestions("K02",
            (0.6m, 1m), (0.6m, 1m), (0.6m, 1m)));
        var item = assessment.FullAssessment.Single(i => i.TargetRef == "K02");
        Assert.Equal(MasteryLabel.PARTIAL, item.MasteryLabel);
    }

    [Fact]
    public void AS_A_03b_Exactly50_NeedsImprovement()
    {
        var (_, assessment) = BuildProfile(CreateKnowledgeQuestions("K02",
            (1m, 2m), (1m, 2m), (1m, 2m)));
        var item = assessment.FullAssessment.Single(i => i.TargetRef == "K02");
        Assert.Equal(MasteryLabel.NEEDS_IMPROVEMENT, item.MasteryLabel);
    }

    [Fact]
    public void AS_A_04_Exactly80_Good()
    {
        var (_, assessment) = BuildProfile(CreateKnowledgeQuestions("K02",
            (1m, 1m), (1m, 1m), (0.4m, 1m)));
        var item = assessment.FullAssessment.Single(i => i.TargetRef == "K02");
        Assert.Equal(MasteryLabel.GOOD, item.MasteryLabel);
    }

    [Fact]
    public void AS_A_05_RollupIsSumNotAverageOfChildRates()
    {
        var chapterId = Guid.NewGuid();
        var lessonId = Guid.NewGuid();
        var k1 = Guid.NewGuid();
        var k2 = Guid.NewGuid();
        var nodes = new Dictionary<Guid, RawCurriculumNode>
        {
            [chapterId] = new(chapterId, "CH01", "CH01", null, "Chapter"),
            [lessonId] = new(lessonId, "L01", "L01", chapterId, "Lesson"),
            [k1] = new(k1, "K01", "K01", lessonId, "Knowledge"),
            [k2] = new(k2, "K02", "K02", lessonId, "Knowledge")
        };

        // Spec §13.1: K01=3/3, K02=1/6 → CH01=4/9
        var questions = new List<RawQuestionData>
        {
            Q(k1, 1, 1, "Recognize"),
            Q(k1, 1, 1, "Recognize"),
            Q(k1, 1, 1, "Understand"),
            Q(k2, 0, 2, "Apply"),
            Q(k2, 1, 2, "Apply"),
            Q(k2, 0, 2, "Understand")
        };
        var attempt = new RawAttemptData(
            Guid.NewGuid(), Guid.NewGuid(), "Demo", true,
            DateTime.UtcNow, DateTime.UtcNow.AddMinutes(-40), 60, questions);
        var scope = new AssessmentScope(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, null);
        var dataset = _normalizer.Normalize(scope, [attempt], [], nodes);
        var analytics = _calculator.Calculate(dataset);
        var assessment = _processor.Evaluate(analytics);

        var ch = analytics.ChapterMetrics.Single(m => m.NodeKey == "CH01");
        Assert.Equal(4m, ch.EarnedScore);
        Assert.Equal(9m, ch.PossibleScore);
        Assert.Equal(Math.Round(4.0 / 9.0, 4), ch.AchievementRate);

        Assert.Contains(assessment.FullAssessment, i => i.TargetRef == "K01");
        Assert.Contains(assessment.FullAssessment, i => i.TargetRef == "K02");
        Assert.Contains(assessment.FullAssessment, i => i.TargetRef == "CH01");
        Assert.True(assessment.FullAssessment.Count >= assessment.Strengths.Count + assessment.Weaknesses.Count);
    }

    [Fact]
    public void AS_A_07_FiveAssignments_TrendInsufficient()
    {
        var attempts = Enumerable.Range(0, 5)
            .Select(i => GradedAttempt(DateTime.UtcNow.AddDays(i), 5m + i))
            .ToList();
        var scope = new AssessmentScope(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, null);
        var dataset = _normalizer.Normalize(scope, attempts, [], new Dictionary<Guid, RawCurriculumNode>());
        var analytics = _calculator.Calculate(dataset);
        var assessment = _processor.Evaluate(analytics);

        Assert.Null(analytics.SubjectTrend);
        var trend = assessment.FullAssessment.Single(i => i.Dimension == AssessmentDimension.TREND);
        Assert.Equal(AssessmentStatus.INSUFFICIENT_DATA, trend.Status);
    }

    [Fact]
    public void AS_A_10_NoEssaySteps_InsufficientErrorEvidence()
    {
        var (_, assessment) = BuildProfile(CreateKnowledgeQuestions("K01", (1m, 1m), (1m, 1m), (1m, 1m)));
        var error = assessment.FullAssessment.Single(i => i.Dimension == AssessmentDimension.ERROR);
        Assert.Equal(AssessmentStatus.INSUFFICIENT_DATA, error.Status);
        Assert.Contains("INSUFFICIENT_ERROR_EVIDENCE", error.ReasonCodes);
    }

    [Fact]
    public void Pace_ComputesTimeRatio_WhenDurationKnown()
    {
        var knowledgeId = Guid.NewGuid();
        var nodes = new Dictionary<Guid, RawCurriculumNode>
        {
            [knowledgeId] = new(knowledgeId, "K1", "K1", null, "Knowledge")
        };
        var started = DateTime.UtcNow.AddMinutes(-40);
        var submitted = DateTime.UtcNow;
        var attempt = new RawAttemptData(
            Guid.NewGuid(), Guid.NewGuid(), "KT", true, submitted, started, 60,
            [Q(knowledgeId, 1, 1, "Recognize")]);
        var scope = new AssessmentScope(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, null);
        var analytics = _calculator.Calculate(_normalizer.Normalize(scope, [attempt], [], nodes));
        var pace = Assert.Single(analytics.RecentPace);
        Assert.Equal(Math.Round(40m / 60m, 3), pace.TimeRatio);
        Assert.Equal("NOT_FAST", pace.PaceLabel);
    }

    [Fact]
    public void Highlights_AreSubsetOfFullAssessment()
    {
        var (_, assessment) = BuildProfile(CreateKnowledgeQuestions("K01",
            (1m, 1m), (1m, 1m), (1m, 1m)));
        var fullIds = assessment.FullAssessment.Select(i => i.AssessmentId).ToHashSet();
        Assert.All(assessment.Strengths, h => Assert.Contains(h.AssessmentRef, fullIds));
        Assert.All(assessment.Weaknesses, h => Assert.Contains(h.AssessmentRef, fullIds));
    }

    [Fact]
    public void StrengthHighlights_HideOrphanKnowledge_AndRollUpUnderGoodChapter()
    {
        // Chapter GOOD (≥80%): show chapter, hide lesson/knowledge under it.
        // Other knowledge GOOD but chapter not GOOD: hide orphan knowledge.
        var chGood = Guid.NewGuid();
        var lGood = Guid.NewGuid();
        var kGoodUnder = Guid.NewGuid();
        var chWeak = Guid.NewGuid();
        var lWeak = Guid.NewGuid();
        var kOrphanGood = Guid.NewGuid();

        var nodes = new Dictionary<Guid, RawCurriculumNode>
        {
            [chGood] = new(chGood, "cd.ch01", "Chương 1", null, "Chapter"),
            [lGood] = new(lGood, "cd.ch01.b01", "Bài 1", chGood, "Lesson"),
            [kGoodUnder] = new(kGoodUnder, "cd.ch01.b01.k01", "K1 tốt", lGood, "Knowledge"),
            [chWeak] = new(chWeak, "cd.ch02", "Chương 2", null, "Chapter"),
            [lWeak] = new(lWeak, "cd.ch02.b01", "Bài 2", chWeak, "Lesson"),
            [kOrphanGood] = new(kOrphanGood, "cd.ch02.b01.k01", "K orphan tốt", lWeak, "Knowledge"),
        };

        // ch01: 3/3 = 100% GOOD; ch02: k orphan 3/3 GOOD but pad chapter down with low-score Qs on same knowledge only
        // → need chapter-level weak: add more questions on orphan knowledge? That would make chapter good too.
        // Better: orphan knowledge 3 perfect + sibling knowledge 0/6 so chapter ~33% not GOOD.
        var kSiblingWeak = Guid.NewGuid();
        nodes[kSiblingWeak] = new(kSiblingWeak, "cd.ch02.b01.k02", "K sibling yếu", lWeak, "Knowledge");

        var questions = new List<RawQuestionData>
        {
            Q(kGoodUnder, 1, 1, "Recognize"),
            Q(kGoodUnder, 1, 1, "Recognize"),
            Q(kGoodUnder, 1, 1, "Recognize"),
            Q(kOrphanGood, 1, 1, "Recognize"),
            Q(kOrphanGood, 1, 1, "Recognize"),
            Q(kOrphanGood, 1, 1, "Recognize"),
            Q(kSiblingWeak, 0, 1, "Apply"),
            Q(kSiblingWeak, 0, 1, "Apply"),
            Q(kSiblingWeak, 0, 1, "Apply"),
            Q(kSiblingWeak, 0, 1, "Apply"),
            Q(kSiblingWeak, 0, 1, "Apply"),
            Q(kSiblingWeak, 0, 1, "Apply"),
        };
        var attempt = new RawAttemptData(
            Guid.NewGuid(), Guid.NewGuid(), "A", true,
            DateTime.UtcNow, DateTime.UtcNow.AddMinutes(-40), 60, questions);
        var scope = new AssessmentScope(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, null);
        var assessment = _processor.Evaluate(
            _calculator.Calculate(_normalizer.Normalize(scope, [attempt], [], nodes)));

        Assert.Contains(assessment.Strengths, h => h.AssessmentRef == "CHAPTER:cd.ch01");
        Assert.DoesNotContain(assessment.Strengths, h => h.AssessmentRef.Contains("cd.ch01.b01", StringComparison.Ordinal));
        Assert.DoesNotContain(assessment.Strengths, h => h.AssessmentRef == "KNOWLEDGE:cd.ch02.b01.k01");
        Assert.DoesNotContain(assessment.Strengths, h => h.AssessmentRef.StartsWith("KNOWLEDGE:", StringComparison.OrdinalIgnoreCase));

        // ch02 is weak overall → highlight chapter, not every weak knowledge under it.
        Assert.Contains(assessment.Weaknesses, h => h.AssessmentRef == "CHAPTER:cd.ch02");
        Assert.DoesNotContain(assessment.Weaknesses, h => h.AssessmentRef.StartsWith("KNOWLEDGE:cd.ch02", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ReviewPriorities_AreCappedAtThreeKnowledgeWeaknesses()
    {
        var chapterId = Guid.NewGuid();
        var lessonId = Guid.NewGuid();
        var nodes = new Dictionary<Guid, RawCurriculumNode>
        {
            [chapterId] = new(chapterId, "cd.ch01", "Ch1", null, "Chapter"),
            [lessonId] = new(lessonId, "cd.ch01.b01", "L1", chapterId, "Lesson"),
        };
        var knowledgeIds = new List<Guid>();
        for (var i = 1; i <= 5; i++)
        {
            var kid = Guid.NewGuid();
            knowledgeIds.Add(kid);
            nodes[kid] = new(kid, $"cd.ch01.b01.k{i:00}", $"K{i}", lessonId, "Knowledge");
        }

        var questions = knowledgeIds
            .SelectMany(kid => Enumerable.Range(0, 3).Select(_ => Q(kid, 0, 1, "Recognize")))
            .ToList();
        var attempt = new RawAttemptData(
            Guid.NewGuid(), Guid.NewGuid(), "A", true,
            DateTime.UtcNow, DateTime.UtcNow.AddMinutes(-40), 60, questions);
        var scope = new AssessmentScope(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, null);
        var assessment = _processor.Evaluate(
            _calculator.Calculate(_normalizer.Normalize(scope, [attempt], [], nodes)));

        Assert.True(assessment.ReviewPriorities.Count <= 3);
        Assert.Equal(3, assessment.ReviewPriorities.Count);
        Assert.All(assessment.ReviewPriorities, r => Assert.StartsWith("cd.ch01.b01.k", r.TargetRef));
    }

    private (StudentAnalyticalProfile Analytics, StudentAssessmentProfileV2 Assessment) BuildProfile(
        (IReadOnlyList<RawAttemptData> Attempts, IReadOnlyDictionary<Guid, RawCurriculumNode> Nodes) input)
    {
        var scope = new AssessmentScope(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, null);
        var dataset = _normalizer.Normalize(scope, input.Attempts, [], input.Nodes);
        var analytics = _calculator.Calculate(dataset);
        return (analytics, _processor.Evaluate(analytics));
    }

    private static (IReadOnlyList<RawAttemptData>, IReadOnlyDictionary<Guid, RawCurriculumNode>)
        CreateKnowledgeQuestions(string key, params (decimal Earned, decimal Possible)[] scores)
    {
        var knowledgeId = Guid.NewGuid();
        var lessonId = Guid.NewGuid();
        var chapterId = Guid.NewGuid();
        var nodes = new Dictionary<Guid, RawCurriculumNode>
        {
            [chapterId] = new(chapterId, "CH", "CH", null, "Chapter"),
            [lessonId] = new(lessonId, "L", "L", chapterId, "Lesson"),
            [knowledgeId] = new(knowledgeId, key, key, lessonId, "Knowledge")
        };
        var questions = scores
            .Select(s => Q(knowledgeId, s.Earned, s.Possible, "Recognize"))
            .ToList();
        var attempt = new RawAttemptData(
            Guid.NewGuid(), Guid.NewGuid(), "A", true,
            DateTime.UtcNow, DateTime.UtcNow.AddMinutes(-30), 45, questions);
        return ([attempt], nodes);
    }

    private static RawQuestionData Q(Guid knowledgeId, decimal earned, decimal possible, string cognitive) =>
        new(Guid.NewGuid(), true, earned, possible, "FINAL", false, knowledgeId, true, cognitive, []);

    private static RawAttemptData GradedAttempt(DateTime submitted, decimal earnedOn10)
    {
        var qid = Guid.NewGuid();
        return new RawAttemptData(
            Guid.NewGuid(), Guid.NewGuid(), "A", true, submitted, submitted.AddMinutes(-30), 60,
            [new RawQuestionData(qid, true, earnedOn10, 10m, "FINAL", false, null, false, null, [])]);
    }
}

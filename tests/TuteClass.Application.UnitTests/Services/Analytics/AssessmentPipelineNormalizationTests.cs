using TuteClass.Application.Services.Analytics;
using TuteClass.Application.Services.Analytics.Models;

namespace TuteClass.Application.UnitTests.Services.Analytics;

public sealed class AssessmentPipelineNormalizationTests
{
    private readonly AssessmentDataNormalizer _normalizer = new();
    private static readonly AssessmentScope Scope = new(
        Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, null);

    [Fact]
    public void AS_N_01_AnsweredGraded_ConfirmedTag_EligibleForMastery()
    {
        var knowledgeId = Guid.NewGuid();
        var dataset = NormalizeSingle(
            HasAnswer: true,
            Earned: 1m,
            Possible: 1m,
            Grading: "FINAL",
            KnowledgeId: knowledgeId,
            TagConfirmed: true,
            nodes: NodeTree(knowledgeId));

        Assert.Equal(1, dataset.DataQuality.EligibleForMastery);
        Assert.Equal(AnswerStatus.ANSWERED_GRADED, dataset.QuestionResults[0].AnswerStatus);
        Assert.NotNull(dataset.QuestionResults[0].CurriculumRef);
    }

    [Fact]
    public void AS_N_02_ZeroScoreAnswered_StillMasteryEligible()
    {
        var knowledgeId = Guid.NewGuid();
        var dataset = NormalizeSingle(
            HasAnswer: true,
            Earned: 0m,
            Possible: 2m,
            Grading: "FINAL",
            KnowledgeId: knowledgeId,
            TagConfirmed: true,
            nodes: NodeTree(knowledgeId));

        Assert.Equal(1, dataset.DataQuality.EligibleForMastery);
        Assert.Equal(0m, dataset.QuestionResults[0].EarnedScore);
        Assert.NotEqual(AnswerStatus.BLANK, dataset.QuestionResults[0].AnswerStatus);
    }

    [Fact]
    public void AS_N_03_Blank_NotInMasterySample()
    {
        var knowledgeId = Guid.NewGuid();
        var dataset = NormalizeSingle(
            HasAnswer: false,
            Earned: 0m,
            Possible: 1m,
            Grading: "FINAL",
            KnowledgeId: knowledgeId,
            TagConfirmed: true,
            nodes: NodeTree(knowledgeId));

        Assert.Equal(AnswerStatus.BLANK, dataset.QuestionResults[0].AnswerStatus);
        Assert.Equal(0, dataset.DataQuality.EligibleForMastery);
        Assert.Equal(1, dataset.DataQuality.BlankCount);
    }

    [Fact]
    public void AS_N_04_EssayPending_NotInMastery()
    {
        var knowledgeId = Guid.NewGuid();
        var dataset = NormalizeSingle(
            HasAnswer: true,
            Earned: null,
            Possible: 2m,
            Grading: "PENDING",
            KnowledgeId: knowledgeId,
            TagConfirmed: true,
            nodes: NodeTree(knowledgeId));

        Assert.Equal(0, dataset.DataQuality.EligibleForMastery);
        Assert.True(dataset.QuestionResults[0].AnswerStatus is AnswerStatus.PENDING_GRADING
            or AnswerStatus.UNANSWERED_NOT_GRADED);
    }

    [Fact]
    public void AS_N_05_UnconfirmedTag_NotInMastery()
    {
        var knowledgeId = Guid.NewGuid();
        var dataset = NormalizeSingle(
            HasAnswer: true,
            Earned: 1m,
            Possible: 1m,
            Grading: "FINAL",
            KnowledgeId: knowledgeId,
            TagConfirmed: false,
            nodes: NodeTree(knowledgeId));

        Assert.Equal(0, dataset.DataQuality.EligibleForMastery);
        Assert.Equal(1, dataset.DataQuality.InvalidTagCount);
    }

    [Fact]
    public void AS_N_06_TwoAttempts_SelectsLatestGradedOnly()
    {
        var assignmentId = Guid.NewGuid();
        var knowledgeId = Guid.NewGuid();
        var q = new RawQuestionData(
            Guid.NewGuid(), true, 1m, 1m, "FINAL", false, knowledgeId, true, "Recognize", []);
        var older = new RawAttemptData(
            Guid.NewGuid(), assignmentId, "A", true,
            DateTime.UtcNow.AddDays(-2), DateTime.UtcNow.AddDays(-2), 60, [q]);
        var newer = new RawAttemptData(
            Guid.NewGuid(), assignmentId, "A", true,
            DateTime.UtcNow.AddDays(-1), DateTime.UtcNow.AddDays(-1), 60,
            [q with { QuestionId = Guid.NewGuid(), EarnedScore = 0m }]);

        var dataset = _normalizer.Normalize(Scope, [older, newer], [], NodeTree(knowledgeId));
        Assert.Single(dataset.Provenance.AttemptIds);
        Assert.Equal(newer.AttemptId, dataset.Provenance.AttemptIds[0]);
        Assert.Equal(0m, dataset.QuestionResults[0].EarnedScore);
    }

    [Fact]
    public void AS_N_07_ZeroPossibleScore_DoesNotThrow()
    {
        var knowledgeId = Guid.NewGuid();
        var dataset = NormalizeSingle(
            HasAnswer: true,
            Earned: 0m,
            Possible: 0m,
            Grading: "FINAL",
            KnowledgeId: knowledgeId,
            TagConfirmed: true,
            nodes: NodeTree(knowledgeId));

        Assert.Equal(0m, dataset.QuestionResults[0].PossibleScore);
    }

    [Fact]
    public void AS_N_08_MissingCurriculumNode_WarnsAndNoTag()
    {
        var missingId = Guid.NewGuid();
        var dataset = NormalizeSingle(
            HasAnswer: true,
            Earned: 1m,
            Possible: 1m,
            Grading: "FINAL",
            KnowledgeId: missingId,
            TagConfirmed: true,
            nodes: new Dictionary<Guid, RawCurriculumNode>());

        Assert.Null(dataset.QuestionResults[0].CurriculumRef);
        Assert.Contains(dataset.DataQuality.QualityWarnings, w => w.StartsWith("MISSING_CURRICULUM_NODE"));
        Assert.Equal(0, dataset.DataQuality.EligibleForMastery);
    }

    [Fact]
    public void CancelledSession_NotEligibleAttendance()
    {
        var dataset = _normalizer.Normalize(
            Scope,
            [],
            [new RawSessionData(Guid.NewGuid(), DateTime.UtcNow, false, "Cancelled")],
            new Dictionary<Guid, RawCurriculumNode>());

        Assert.False(dataset.Attendance[0].IsEligible);
    }

    private UnifiedAssessmentDataset NormalizeSingle(
        bool HasAnswer,
        decimal? Earned,
        decimal Possible,
        string Grading,
        Guid KnowledgeId,
        bool TagConfirmed,
        IReadOnlyDictionary<Guid, RawCurriculumNode> nodes)
    {
        var attempt = new RawAttemptData(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "KT",
            true,
            DateTime.UtcNow,
            DateTime.UtcNow.AddMinutes(-40),
            60,
            [
                new RawQuestionData(
                    Guid.NewGuid(), HasAnswer, Earned, Possible, Grading, false,
                    KnowledgeId, TagConfirmed, "Recognize", [])
            ]);
        return _normalizer.Normalize(Scope, [attempt], [], nodes);
    }

    private static Dictionary<Guid, RawCurriculumNode> NodeTree(Guid knowledgeId)
    {
        var chapterId = Guid.NewGuid();
        var lessonId = Guid.NewGuid();
        return new Dictionary<Guid, RawCurriculumNode>
        {
            [chapterId] = new(chapterId, "CH1", "Chương 1", null, "Chapter"),
            [lessonId] = new(lessonId, "L1", "Bài 1", chapterId, "Lesson"),
            [knowledgeId] = new(knowledgeId, "K1", "Kiến thức 1", lessonId, "Knowledge")
        };
    }
}

using System.Text.Json;
using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.Services.Assignments;

public sealed class QuestionTagApplicatorTests
{
    [Fact]
    public void Apply_DropsUnknownNodes_AndConfirmsOnlyAtThreshold()
    {
        var known = Guid.NewGuid();
        var unknown = Guid.NewGuid();
        var confirmed = Question("Câu chắc");
        var low = Question("Câu chưa chắc");
        var invalid = Question("Câu lệch");
        var suggestions = new[]
        {
            new QuestionTagSuggestion(confirmed.QuestionId!.Value, known, "Apply", 0.7m),
            new QuestionTagSuggestion(low.QuestionId!.Value, known, "Understand", 0.69m),
            new QuestionTagSuggestion(invalid.QuestionId!.Value, unknown, "Recognize", 0.95m),
        };

        var tagged = QuestionTagApplicator.Apply(
            [confirmed, low, invalid],
            suggestions,
            new HashSet<Guid> { known });

        Assert.Equal(known, tagged[0].CurriculumNodeId);
        Assert.Equal(CognitiveLevel.Apply.ToString(), tagged[0].CognitiveLevel);
        Assert.True(tagged[0].TagConfirmed);
        Assert.Equal(QuestionTagSource.AiSuggested.ToString(), tagged[0].TagSource);

        Assert.Equal(known, tagged[1].CurriculumNodeId);
        Assert.False(tagged[1].TagConfirmed);
        Assert.Contains(tagged[1].ReviewIssues!, issue => issue.Code == "tagNeedsConfirmation");

        Assert.Null(tagged[2].CurriculumNodeId);
        Assert.False(tagged[2].TagConfirmed);
    }

    [Fact]
    public void ApplyMatrixTags_KeepsMatrixLevelWhenAiDifficultyDiffers()
    {
        var nodeId = Guid.NewGuid();
        var raw = JsonSerializer.SerializeToElement(new
        {
            sequence = 1,
            question_type = "mcq",
            stem = "Tính đạo hàm",
            difficulty = "hard",
            score = 1,
            choices = new[] { new { label = "A", content = "1" } },
            correct_labels = new[] { "A" },
        });
        var parsed = AssignmentGenerationResultMapper.ToExamImportResult("Đề", [raw]);
        var tagged = AssignmentGenerationResultMapper.ApplyMatrixTags(
            parsed,
            [raw],
            [new QuestionTagSlot(1, nodeId, CognitiveLevel.Recognize)]);

        var question = Assert.Single(tagged.Questions!);
        Assert.Equal(nodeId, question.CurriculumNodeId);
        Assert.Equal(CognitiveLevel.Recognize.ToString(), question.CognitiveLevel);
        Assert.True(question.TagConfirmed);
        Assert.Equal(QuestionTagSource.Matrix.ToString(), question.TagSource);
        Assert.Contains(question.ReviewIssues!, issue => issue.Code == "difficultyMismatch");
    }

    [Fact]
    public void ApplyOfficial_OmitsUnconfirmedKnowledge()
    {
        var nodeId = Guid.NewGuid();
        var question = new AssignmentQuestion();
        QuestionTagFields.ApplyOfficial(question, new ExamImportReviewQuestionDto(
            Guid.NewGuid(),
            1,
            "MCQ",
            "Đề",
            1,
            null,
            [],
            [],
            CurriculumNodeId: nodeId,
            CognitiveLevel: "Apply",
            TagSource: QuestionTagSource.AiSuggested.ToString(),
            TagConfidence: 0.4m,
            TagConfirmed: false));

        Assert.Null(question.CurriculumNodeId);
        Assert.False(question.TagConfirmed);

        QuestionTagFields.ApplyOfficial(question, new ExamImportReviewQuestionDto(
            Guid.NewGuid(),
            1,
            "MCQ",
            "Đề",
            1,
            null,
            [],
            [],
            CurriculumNodeId: nodeId,
            CognitiveLevel: "Apply",
            TagSource: QuestionTagSource.AiSuggested.ToString(),
            TagConfidence: 0.8m,
            TagConfirmed: true));

        Assert.Equal(nodeId, question.CurriculumNodeId);
        Assert.Equal(CognitiveLevel.Apply, question.CognitiveLevel);
        Assert.True(question.TagConfirmed);
        Assert.Equal(0.8m, question.TagConfidence);
    }

    private static ExamImportParsedQuestion Question(string stem) => new(
        QuestionId: Guid.NewGuid(),
        OrderIndex: 1,
        QuestionType: "mcq",
        Content: stem,
        Score: 1,
        Explanation: null,
        Choices: [],
        Options: null,
        ReviewIssues: []);
}

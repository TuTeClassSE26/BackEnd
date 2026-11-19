using System.Text.Json;
using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Domain.Entities.Assignments;

namespace TuteClass.Application.UnitTests.Services.Assignments;

public class McqErrorCauseWriterTests
{
    [Fact]
    public void WrongMcq_WritesUnknownCause_NotTaxonomy()
    {
        var correct = Guid.NewGuid();
        var wrong = Guid.NewGuid();
        var question = new AssignmentQuestion
        {
            QuestionId = Guid.NewGuid(),
            QuestionType = "MULTIPLE_CHOICE",
            Score = 1,
            Options =
            [
                new AssignmentQuestionOption { OptionId = correct, IsCorrect = true, Content = "A" },
                new AssignmentQuestionOption { OptionId = wrong, IsCorrect = false, Content = "B" }
            ]
        };
        var answer = new StudentAnswer
        {
            AnswerId = Guid.NewGuid(),
            QuestionId = question.QuestionId,
            SelectedOptionId = wrong,
            Score = 0
        };

        var json = McqErrorCauseWriter.EnsureWrongAnswerUnknownCause(question, answer)!;
        using var doc = JsonDocument.Parse(json);
        Assert.Equal("WRONG_ANSWER", doc.RootElement.GetProperty("resultStatus").GetString());
        Assert.Equal("ERROR_CAUSE_UNKNOWN", doc.RootElement.GetProperty("errorCause").GetString());
        Assert.DoesNotContain("ALGEBRAIC_ERROR", json, StringComparison.Ordinal);
        Assert.DoesNotContain("FORMULA_ERROR", json, StringComparison.Ordinal);
    }

    [Fact]
    public void CorrectMcq_DoesNotWriteCause()
    {
        var correct = Guid.NewGuid();
        var question = new AssignmentQuestion
        {
            QuestionId = Guid.NewGuid(),
            QuestionType = "MCQ",
            Score = 1,
            Options = [new AssignmentQuestionOption { OptionId = correct, IsCorrect = true, Content = "A" }]
        };
        var answer = new StudentAnswer
        {
            SelectedOptionId = correct,
            Score = 1,
            AiFeedbackJson = null
        };
        Assert.Null(McqErrorCauseWriter.EnsureWrongAnswerUnknownCause(question, answer));
    }
}

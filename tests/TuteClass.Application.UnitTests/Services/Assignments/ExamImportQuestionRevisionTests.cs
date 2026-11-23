using FluentAssertions;
using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Application.Services.Assignments.Models;
using Xunit;

namespace TuteClass.Application.UnitTests.Services.Assignments;

public sealed class ExamImportQuestionRevisionTests
{
    private static ExamImportReviewQuestionDto Question(
        string content = "Đề", string? explanation = "Lời giải", string? rubric = null, decimal score = 2m, int order = 1,
        string? choiceText = "A", string? level = null, bool confirmed = false) =>
        new(Guid.NewGuid(), order, "MCQ", content, score, explanation,
            [new ExamImportReviewChoiceDto(Guid.NewGuid(), choiceText ?? "", true, 1, "A")], [],
            Rubric: rubric, CognitiveLevel: level, TagConfirmed: confirmed);

    [Fact]
    public void SameContent_SameRevision_EvenWithDifferentIdsAndIssues()
        => ExamImportQuestionRevision.Of(Question()).Should().Be(ExamImportQuestionRevision.Of(Question()));

    [Fact]
    public void ScoreAndOrder_AreNotPartOfTheRevision()
        => ExamImportQuestionRevision.Of(Question(score: 1m, order: 1)).Should().Be(ExamImportQuestionRevision.Of(Question(score: 3m, order: 4)));

    [Theory]
    [InlineData("content")]
    [InlineData("explanation")]
    [InlineData("rubric")]
    [InlineData("choice")]
    [InlineData("level")]
    [InlineData("confirmed")]
    public void EditableField_ChangesTheRevision(string field)
    {
        var before = ExamImportQuestionRevision.Of(Question());
        var after = ExamImportQuestionRevision.Of(field switch
        {
            "content" => Question(content: "Đề khác"),
            "explanation" => Question(explanation: "Lời giải khác"),
            "rubric" => Question(rubric: "{\"steps\":[]}"),
            "choice" => Question(choiceText: "B"),
            "level" => Question(level: "Apply"),
            _ => Question(confirmed: true),
        });
        after.Should().NotBe(before);
    }

    [Fact]
    public void NullAndEmptyOptionalText_AreTheSameState()
        => ExamImportQuestionRevision.Of(Question(explanation: null, rubric: null))
            .Should().Be(ExamImportQuestionRevision.Of(Question(explanation: "", rubric: "")));

    [Fact]
    public void WithRevision_FillsTheField()
        => ExamImportQuestionRevision.WithRevision(Question()).ContentRevision.Should().NotBeNullOrWhiteSpace();
}

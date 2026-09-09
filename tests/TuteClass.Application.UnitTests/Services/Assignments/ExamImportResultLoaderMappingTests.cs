using FluentAssertions;
using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Application.Services.Assignments.Models;

namespace TuteClass.Application.UnitTests.Services.Assignments;

public sealed class ExamImportResultLoaderMappingTests
{
    [Fact]
    public void MergeQuestions_MapsAiStemSequenceImageAndChoiceLabels()
    {
        var jobId = Guid.NewGuid();
        var questionId = Guid.NewGuid();
        var blockId = Guid.NewGuid();

        var parsed = new ExamImportParsedQuestion(
            QuestionId: questionId,
            OrderIndex: 0,
            QuestionType: "mcq",
            Content: null,
            Score: null,
            Explanation: null,
            Choices:
            [
                new ExamImportParsedChoice(
                    OptionId: null,
                    Content: "A. $x^2$",
                    Label: "A"),
                new ExamImportParsedChoice(
                    OptionId: null,
                    Content: "B. $2x$",
                    Label: "B")
            ],
            Options: null,
            ReviewIssues: null,
            Sequence: 2,
            Stem: "Câu 2. Cho hàm số $y=f(x)$ có đồ thị như hình.\n\n![graph](fig_1.png)",
            Answer: "B",
            Answers: ["B"],
            Image: "fig_1.png",
            SourceBlockIds: [blockId]);

        var merged = ExamImportResultLoader.MergeQuestionsWithCorrections(
            jobId,
            [parsed],
            [],
            null);

        merged.Should().ContainSingle();
        var question = merged[0];
        question.Sequence.Should().Be(2);
        question.OrderIndex.Should().Be(2);
        question.QuestionType.Should().Be("MCQ");
        question.Content.Should().Contain("$y=f(x)$");
        question.ContentFormat.Should().Be("markdown");
        question.ImageKey.Should().Be("fig_1.png");
        question.SourceBlockIds.Should().ContainSingle().Which.Should().Be(blockId);
        question.Choices.Should().HaveCount(2);
        question.Choices[0].Label.Should().Be("A");
        question.Choices[1].Label.Should().Be("B");
        question.Choices[1].IsCorrect.Should().BeTrue();
    }

    [Fact]
    public void MergeQuestions_AcceptsMathpixImageBasenameFromStem()
    {
        var jobId = Guid.NewGuid();
        var filename = "3cc88786-8e49-4bd6-b52f-ae17c558d271-1.jpg";
        var parsed = new ExamImportParsedQuestion(
            QuestionId: Guid.NewGuid(),
            OrderIndex: 1,
            QuestionType: "mcq",
            Content: null,
            Score: null,
            Explanation: null,
            Choices:
            [
                new ExamImportParsedChoice(OptionId: null, Content: "A. 1", Label: "A"),
                new ExamImportParsedChoice(OptionId: null, Content: "B. 2", Label: "B"),
                new ExamImportParsedChoice(OptionId: null, Content: "C. 3", Label: "C"),
                new ExamImportParsedChoice(OptionId: null, Content: "D. 4", Label: "D")
            ],
            Options: null,
            ReviewIssues: null,
            Sequence: 2,
            Stem: $"Câu 2. Cho hàm số $y=f(x)$. ![đồ thị]({filename})",
            Image: null);

        var merged = ExamImportResultLoader.MergeQuestionsWithCorrections(
            jobId,
            [parsed],
            [],
            null);

        merged.Should().ContainSingle();
        merged[0].ImageKey.Should().Be(filename);
    }
}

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
        question.OrderIndex.Should().Be(1);
        question.QuestionType.Should().Be("MCQ");
        question.Content.Should().Contain("$y=f(x)$");
        question.ContentFormat.Should().Be("markdown");
        question.ImageKey.Should().Be("fig_1.png");
        question.SourceBlockIds.Should().ContainSingle().Which.Should().Be(blockId);
        question.PageNumber.Should().BeNull();
        question.Choices.Should().HaveCount(2);
        question.Choices[0].Label.Should().Be("A");
        question.Choices[1].Label.Should().Be("B");
        question.Choices[1].IsCorrect.Should().BeTrue();
    }

    [Fact]
    public void MergeQuestions_MapsMinPageNumberFromSourceBlocks()
    {
        var jobId = Guid.NewGuid();
        var firstBlock = Guid.NewGuid();
        var secondBlock = Guid.NewGuid();
        var parsed = new ExamImportParsedQuestion(
            QuestionId: Guid.NewGuid(),
            OrderIndex: 1,
            QuestionType: "mcq",
            Content: "Pin điện hóa",
            Score: 0.4m,
            Explanation: null,
            Choices:
            [
                new ExamImportParsedChoice(OptionId: null, Content: "A. Zn", Label: "A"),
                new ExamImportParsedChoice(OptionId: null, Content: "B. Fe", Label: "B")
            ],
            Options: null,
            ReviewIssues: null,
            Sequence: 17,
            Stem: "Câu 17. Pin điện hóa",
            SourceBlockIds: [secondBlock, firstBlock]);

        var merged = ExamImportResultLoader.MergeQuestionsWithCorrections(
            jobId,
            [parsed],
            [],
            null,
            blocks:
            [
                new ExamImportParsedBlock(firstBlock, 4, "text", "Câu 17"),
                new ExamImportParsedBlock(secondBlock, 5, "table", "tabular"),
                new ExamImportParsedBlock(Guid.NewGuid(), 1, "text", "unrelated"),
            ]);

        merged.Should().ContainSingle();
        merged[0].PageNumber.Should().Be(4);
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

    [Fact]
    public void MergeQuestions_KeepsDocumentArrayOrder_WhenSequenceRepeatsAcrossSections()
    {
        var jobId = Guid.NewGuid();
        var phanI = Guid.NewGuid();
        var phanIi = Guid.NewGuid();

        var questions = new[]
        {
            new ExamImportParsedQuestion(
                QuestionId: phanI,
                OrderIndex: 0,
                QuestionType: "mcq",
                Content: null,
                Score: null,
                Explanation: null,
                Choices:
                [
                    new ExamImportParsedChoice(OptionId: null, Content: "1", Label: "A"),
                    new ExamImportParsedChoice(OptionId: null, Content: "2", Label: "B")
                ],
                Options: null,
                ReviewIssues: null,
                Sequence: 1,
                Stem: "PHẦN I Câu 1"),
            new ExamImportParsedQuestion(
                QuestionId: phanIi,
                OrderIndex: 0,
                QuestionType: "mcq",
                Content: null,
                Score: null,
                Explanation: null,
                Choices:
                [
                    new ExamImportParsedChoice(OptionId: null, Content: "đúng", Label: "a"),
                    new ExamImportParsedChoice(OptionId: null, Content: "sai", Label: "b")
                ],
                Options: null,
                ReviewIssues: null,
                Sequence: 1,
                Stem: "PHẦN II Câu 1")
        };

        var merged = ExamImportResultLoader.MergeQuestionsWithCorrections(
            jobId,
            questions,
            [],
            null);

        merged.Should().HaveCount(2);
        merged[0].QuestionId.Should().Be(phanI);
        merged[0].OrderIndex.Should().Be(1);
        merged[0].Sequence.Should().Be(1);
        merged[0].Content.Should().Be("PHẦN I Câu 1");
        merged[1].QuestionId.Should().Be(phanIi);
        merged[1].OrderIndex.Should().Be(2);
        merged[1].Sequence.Should().Be(1);
        merged[1].Content.Should().Be("PHẦN II Câu 1");
    }

    [Fact]
    public void ValidateQuestionsForPublication_AllowsMultipleCorrectMcqChoices()
    {
        var questions = new[]
        {
            new ExamImportReviewQuestionDto(
                QuestionId: Guid.NewGuid(),
                OrderIndex: 1,
                QuestionType: "MCQ",
                Content: "Chọn các phát biểu đúng",
                Score: 10m,
                Explanation: null,
                Choices:
                [
                    new ExamImportReviewChoiceDto(Guid.NewGuid(), "A", true, 1, "A"),
                    new ExamImportReviewChoiceDto(Guid.NewGuid(), "B", true, 2, "B"),
                    new ExamImportReviewChoiceDto(Guid.NewGuid(), "C", false, 3, "C"),
                    new ExamImportReviewChoiceDto(Guid.NewGuid(), "D", false, 4, "D")
                ],
                ReviewIssues: [])
        };

        var act = () => ExamImportResultLoader.ValidateQuestionsForPublication(questions);

        act.Should().NotThrow();
    }

    [Fact]
    public void CollectReviewImageFilenames_IncludesImageKeyStemChoicesAndExplanation()
    {
        var questions = new List<ExamImportReviewQuestionDto>
        {
            new(
                QuestionId: Guid.NewGuid(),
                OrderIndex: 1,
                QuestionType: "MCQ",
                Content: "Stem ![](fig_stem.png) and again ![](fig_stem.png)",
                Score: 1m,
                Explanation: "See ![](fig_explain.webp)",
                Choices: [new ExamImportReviewChoiceDto(Guid.NewGuid(), "A ![](fig_choice.jpg)", true, 1, "A")],
                ReviewIssues: [],
                ImageKey: "fig_cover.png")
        };

        var names = ExamImportResultLoader.CollectReviewImageFilenames(questions);

        names.Should().Equal("fig_cover.png", "fig_stem.png", "fig_explain.webp", "fig_choice.jpg");
    }

    [Fact]
    public void CollectReviewImageFilenames_IncludesPdfAndDocxLinks()
    {
        var questions = new List<ExamImportReviewQuestionDto>
        {
            new(
                QuestionId: Guid.NewGuid(),
                OrderIndex: 1,
                QuestionType: "MCQ",
                Content: "Stem [bang.pdf](guid.pdf)",
                Score: 1m,
                Explanation: "See [ghi chu.docx](note.docx)",
                Choices: [new ExamImportReviewChoiceDto(Guid.NewGuid(), "A", true, 1, "A")],
                ReviewIssues: [],
                ImageKey: null)
        };

        var names = ExamImportResultLoader.CollectReviewImageFilenames(questions);

        names.Should().Equal("guid.pdf", "note.docx");
    }

    [Fact]
    public void AliasDocumentLinkTitles_MapsOriginalFilenameOntoPresignedHref()
    {
        var questions = new List<ExamImportReviewQuestionDto>
        {
            new(
                QuestionId: Guid.NewGuid(),
                OrderIndex: 1,
                QuestionType: "MCQ",
                Content: "Stem [Mathvn_2cot.pdf](d804b0495b5143ed8705bd44e0893383.pdf)",
                Score: 1m,
                Explanation: null,
                Choices: [],
                ReviewIssues: [],
                ImageKey: null)
        };
        var urls = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["d804b0495b5143ed8705bd44e0893383.pdf"] = "https://signed.example/guid.pdf"
        };

        ExamImportResultLoader.AliasDocumentLinkTitles(questions, urls);

        urls.Should().ContainKey("Mathvn_2cot.pdf")
            .WhoseValue.Should().Be("https://signed.example/guid.pdf");
    }

    [Fact]
    public void CollectReviewImageFilenames_IncludesHtmlImgAndAnchorAssets()
    {
        var questions = new List<ExamImportReviewQuestionDto>
        {
            new(
                QuestionId: Guid.NewGuid(),
                OrderIndex: 1,
                QuestionType: "MCQ",
                Content: """<p>Cho <img src="fig_html.png" alt=""> <a href="notes.docx">file</a></p>""",
                Score: 1m,
                Explanation: null,
                Choices: [],
                ReviewIssues: [],
                ImageKey: null)
        };

        var names = ExamImportResultLoader.CollectReviewImageFilenames(questions);

        names.Should().Equal("fig_html.png", "notes.docx");
    }
}

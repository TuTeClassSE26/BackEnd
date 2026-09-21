using FluentAssertions;
using TuteClass.Application.Services.Assignments.Helpers;

namespace TuteClass.Application.UnitTests.Services.Assignments;

public sealed class ExamImportQuestionImageCollectorTests
{
    [Fact]
    public void CollectObjectKeys_IncludesImageKeyAndMarkdownFromStemAndOptions_CappedAtFiveFilenames()
    {
        var jobId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");

        var keys = ExamImportQuestionImageCollector.CollectObjectKeys(
            jobId,
            "fig_stem.png",
            "Đề ![a](fig_a.png) và ![b](https://cdn.example/fig_b.jpg)",
            [
                "![opt](opt_1.webp)",
                "Không ảnh",
                "![dup](fig_stem.png)",
                "![more](fig_c.gif)",
                "![overflow](fig_d.png)"
            ]);

        var filenames = ExamImportQuestionImageCollector.CollectFilenames(
            "fig_stem.png",
            "Đề ![a](fig_a.png) và ![b](https://cdn.example/fig_b.jpg)",
            [
                "![opt](opt_1.webp)",
                "Không ảnh",
                "![dup](fig_stem.png)",
                "![more](fig_c.gif)",
                "![overflow](fig_d.png)"
            ]);

        filenames.Should().Equal("fig_stem.png", "fig_a.png", "fig_b.jpg", "opt_1.webp", "fig_c.gif");
        keys.Should().Equal(
            $"imports/{jobId}/figures/fig_stem.png",
            $"imports/{jobId}/crops/fig_stem.png",
            $"imports/{jobId}/figures/fig_a.png",
            $"imports/{jobId}/crops/fig_a.png",
            $"imports/{jobId}/figures/fig_b.jpg",
            $"imports/{jobId}/crops/fig_b.jpg",
            $"imports/{jobId}/figures/opt_1.webp",
            $"imports/{jobId}/crops/opt_1.webp",
            $"imports/{jobId}/figures/fig_c.gif",
            $"imports/{jobId}/crops/fig_c.gif");
        filenames.Should().HaveCount(ExamImportQuestionImageCollector.MaxImages);
        filenames.Should().NotContain("fig_d.png");
    }

    [Fact]
    public void CollectFilenames_IgnoresUnknownMarkdownAssets()
    {
        var names = ExamImportQuestionImageCollector.CollectFilenames(
            "not-an-image",
            "Xem ![](skip.txt) và [zip](notes.zip)");

        names.Should().BeEmpty();
    }

    [Fact]
    public void CollectFilenames_IncludesExplanationImagesAndDocuments()
    {
        var jobId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
        var names = ExamImportQuestionImageCollector.CollectFilenames(
            null,
            "Đề [file](notes.pdf) ![h](fig.png)",
            ["A", "Lời giải ![g](sol.webp) [mẫu](guide.docx)"]);

        names.Should().Equal("fig.png", "sol.webp", "notes.pdf", "guide.docx");

        var keys = ExamImportQuestionImageCollector.CollectObjectKeys(
            jobId,
            null,
            "Đề [file](notes.pdf) ![h](fig.png)",
            ["Lời giải ![g](sol.webp) [mẫu](guide.docx)"]);

        keys.Should().Equal(
            $"imports/{jobId}/figures/fig.png",
            $"imports/{jobId}/crops/fig.png",
            $"imports/{jobId}/figures/sol.webp",
            $"imports/{jobId}/crops/sol.webp",
            $"imports/{jobId}/figures/notes.pdf",
            $"imports/{jobId}/figures/guide.docx");
    }
}

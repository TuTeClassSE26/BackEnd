using FluentAssertions;
using TuteClass.Application.Services.Assignments.Helpers;

namespace TuteClass.Application.UnitTests.Services.Assignments;

public sealed class ExamImportStorageKeyHelperTests
{
    [Fact]
    public void BuildOriginalKey_PdfFile_ReturnsDeterministicKey()
    {
        var jobId = Guid.Parse("11111111-2222-3333-4444-555555555555");
        var fileName = "De_Thi_Toan_Hoc_Ky_1_2026.pdf";

        var key = ExamImportStorageKeyHelper.BuildOriginalKey(jobId, fileName);

        key.Should().Be("imports/11111111-2222-3333-4444-555555555555/original/source.pdf");
        key.Should().NotContain("De_Thi_Toan_Hoc_Ky_1_2026");
    }

    [Fact]
    public void BuildOriginalKey_DocxFile_ReturnsDeterministicKey()
    {
        var jobId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
        var fileName = "MidtermExamDocument.docx";

        var key = ExamImportStorageKeyHelper.BuildOriginalKey(jobId, fileName);

        key.Should().Be("imports/aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee/original/source.docx");
        key.Should().NotContain("MidtermExamDocument");
    }

    [Theory]
    [InlineData("slides.pptx", "source.pptx")]
    [InlineData("legacy.doc", "source.doc")]
    [InlineData("paper.wpd", "source.wpd")]
    [InlineData("notes.odt", "source.odt")]
    public void BuildOriginalKey_OfficeFormats_PreserveExtension(string fileName, string expectedSuffix)
    {
        var jobId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");

        var key = ExamImportStorageKeyHelper.BuildOriginalKey(jobId, fileName);

        key.Should().Be($"imports/aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee/original/{expectedSuffix}");
    }

    [Fact]
    public void BuildOriginalKey_SameJobIdAndExtension_ProducesExactSameKey()
    {
        var jobId = Guid.NewGuid();

        var key1 = ExamImportStorageKeyHelper.BuildOriginalKey(jobId, "fileA.pdf");
        var key2 = ExamImportStorageKeyHelper.BuildOriginalKey(jobId, "fileB.PDF");

        key1.Should().Be(key2);
        key1.Should().Be($"imports/{jobId}/original/source.pdf");
    }

    [Theory]
    [InlineData("../../../../private/exam.pdf")]
    [InlineData(@"C:\Users\teacher\Downloads\exam.pdf")]
    [InlineData("folder/with spaces/client-name.pdf")]
    public void BuildOriginalKey_ClientPathNeverAppearsInObjectKey(string clientFileName)
    {
        var jobId = Guid.NewGuid();

        var key = ExamImportStorageKeyHelper.BuildOriginalKey(jobId, clientFileName);

        key.Should().Be($"imports/{jobId}/original/source.pdf");
        key.Should().NotContain("private");
        key.Should().NotContain("teacher");
        key.Should().NotContain("client-name");
    }

    [Fact]
    public void BuildPreviewAndResultKeys_ReturnDeterministicPaths()
    {
        var jobId = Guid.Parse("99999999-8888-7777-6666-555555555555");

        var previewKey = ExamImportStorageKeyHelper.BuildPreviewKey(jobId);
        var resultKey = ExamImportStorageKeyHelper.BuildResultKey(jobId);

        previewKey.Should().Be("imports/99999999-8888-7777-6666-555555555555/preview.pdf");
        resultKey.Should().Be("imports/99999999-8888-7777-6666-555555555555/result.json");
    }

    [Fact]
    public void BuildCropKey_ReturnsDeterministicCropPath()
    {
        var jobId = Guid.Parse("11111111-2222-3333-4444-555555555555");
        var key = ExamImportStorageKeyHelper.BuildCropKey(jobId, "fig_1.png");
        key.Should().Be("imports/11111111-2222-3333-4444-555555555555/crops/fig_1.png");
    }

    [Fact]
    public void BuildFigureKey_ReturnsDeterministicFiguresPath()
    {
        var jobId = Guid.Parse("11111111-2222-3333-4444-555555555555");
        var key = ExamImportStorageKeyHelper.BuildFigureKey(
            jobId, "3cc88786-8e49-4bd6-b52f-ae17c558d271-1.jpg");
        key.Should().Be(
            "imports/11111111-2222-3333-4444-555555555555/figures/3cc88786-8e49-4bd6-b52f-ae17c558d271-1.jpg");
    }

    [Fact]
    public void TryBuildSiblingPreviewKey_Docx_ReturnsPreviewPdf()
    {
        ExamImportStorageKeyHelper.TryBuildSiblingPreviewKey(
                "imports/job/figures/notes.docx",
                out var previewKey)
            .Should().BeTrue();
        previewKey.Should().Be("imports/job/figures/notes.preview.pdf");
    }

    [Fact]
    public void TryBuildSiblingPreviewKey_Png_ReturnsFalse()
    {
        ExamImportStorageKeyHelper.TryBuildSiblingPreviewKey("fig.png", out var previewKey)
            .Should().BeFalse();
        previewKey.Should().BeEmpty();
    }

    [Fact]
    public void BuildAttemptAnswerFileKey_UsesAttemptAndAnswerFolders()
    {
        var attemptId = Guid.Parse("11111111-2222-3333-4444-555555555555");
        var answerId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");

        var key = ExamImportStorageKeyHelper.BuildAttemptAnswerFileKey(attemptId, answerId, "bai.docx");

        key.Should().Be("attempts/11111111-2222-3333-4444-555555555555/answers/aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee/bai.docx");
    }
}

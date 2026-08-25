using System.IO.Compression;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Options;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.ExamImports;

namespace TuteClass.Application.UnitTests.Services.ExamImports;

public sealed class ExamImportFileValidatorTests
{
    private readonly ExamImportFileValidator _validator;

    public ExamImportFileValidatorTests()
    {
        var options = Options.Create(new ExamImportOptions { MaxFileSizeMb = 50 });
        _validator = new ExamImportFileValidator(options);
    }

    [Fact]
    public void Validate_ValidPdf_ShouldSucceed()
    {
        using var stream = CreateValidPdfStream();

        var act = () => _validator.Validate(stream, "sample.pdf", "application/pdf", stream.Length);

        act.Should().NotThrow();
    }

    [Fact]
    public void Validate_ValidDocx_ShouldSucceed()
    {
        using var stream = CreateValidDocxStream();

        var act = () => _validator.Validate(
            stream,
            "sample.docx",
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            stream.Length);

        act.Should().NotThrow();
    }

    [Fact]
    public void Validate_EmptyStream_ShouldThrowEmptyExamFile()
    {
        using var stream = new MemoryStream();

        var act = () => _validator.Validate(stream, "sample.pdf", "application/pdf", 0);

        var ex = act.Should().Throw<BadRequestException>().Which;
        ex.Code.Should().Be("EMPTY_EXAM_FILE");
    }

    [Fact]
    public void Validate_NullStream_ShouldThrowEmptyExamFile()
    {
        var act = () => _validator.Validate(null!, "sample.pdf", "application/pdf", 0);

        var ex = act.Should().Throw<BadRequestException>().Which;
        ex.Code.Should().Be("EMPTY_EXAM_FILE");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Validate_EmptyFileName_ShouldThrowEmptyExamFile(string? fileName)
    {
        using var stream = CreateValidPdfStream();

        var act = () => _validator.Validate(stream, fileName!, "application/pdf", stream.Length);

        var ex = act.Should().Throw<BadRequestException>().Which;
        ex.Code.Should().Be("EMPTY_EXAM_FILE");
    }

    [Fact]
    public void Validate_OversizedFile_ShouldThrowExamFileTooLarge()
    {
        var options = Options.Create(new ExamImportOptions { MaxFileSizeMb = 1 });
        var validator = new ExamImportFileValidator(options);

        using var stream = CreateValidPdfStream();
        var fakeLength = 2L * 1024 * 1024; // 2MB > 1MB

        var act = () => validator.Validate(stream, "sample.pdf", "application/pdf", fakeLength);

        var ex = act.Should().Throw<BadRequestException>().Which;
        ex.Code.Should().Be("EXAM_FILE_TOO_LARGE");
    }

    [Theory]
    [InlineData("file.txt", "text/plain")]
    [InlineData("script.exe", "application/x-msdownload")]
    [InlineData("photo.png", "image/png")]
    [InlineData("legacy.doc", "application/msword")]
    [InlineData("table.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")]
    public void Validate_UnsupportedExtension_ShouldThrowUnsupportedExamFileType(string fileName, string contentType)
    {
        using var stream = new MemoryStream("dummy"u8.ToArray());

        var act = () => _validator.Validate(stream, fileName, contentType, stream.Length);

        var ex = act.Should().Throw<BadRequestException>().Which;
        ex.Code.Should().Be("UNSUPPORTED_EXAM_FILE_TYPE");
    }

    [Theory]
    [InlineData("image/jpeg")]
    [InlineData("text/html")]
    [InlineData("application/json")]
    public void Validate_InvalidPdfMimeType_ShouldThrowUnsupportedExamFileType(string contentType)
    {
        using var stream = CreateValidPdfStream();

        var act = () => _validator.Validate(stream, "test.pdf", contentType, stream.Length);

        var ex = act.Should().Throw<BadRequestException>().Which;
        ex.Code.Should().Be("UNSUPPORTED_EXAM_FILE_TYPE");
    }

    [Theory]
    [InlineData("image/png")]
    [InlineData("text/plain")]
    [InlineData("application/pdf")]
    public void Validate_InvalidDocxMimeType_ShouldThrowUnsupportedExamFileType(string contentType)
    {
        using var stream = CreateValidDocxStream();

        var act = () => _validator.Validate(stream, "test.docx", contentType, stream.Length);

        var ex = act.Should().Throw<BadRequestException>().Which;
        ex.Code.Should().Be("UNSUPPORTED_EXAM_FILE_TYPE");
    }

    [Fact]
    public void Validate_FakePdf_MissingSignature_ShouldThrowInvalidExamFile()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("This is not a PDF file"));

        var act = () => _validator.Validate(stream, "fake.pdf", "application/pdf", stream.Length);

        var ex = act.Should().Throw<BadRequestException>().Which;
        ex.Code.Should().Be("INVALID_EXAM_FILE");
    }

    [Fact]
    public void Validate_FakeDocx_NotZip_ShouldThrowInvalidExamFile()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("This is plain text pretending to be a docx"));

        var act = () => _validator.Validate(
            stream,
            "fake.docx",
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            stream.Length);

        var ex = act.Should().Throw<BadRequestException>().Which;
        ex.Code.Should().Be("INVALID_EXAM_FILE");
    }

    [Fact]
    public void Validate_FakeDocx_MissingContentTypes_ShouldThrowInvalidExamFile()
    {
        using var stream = CreateDocxStream(includeContentTypes: false, includeDocumentXml: true);

        var act = () => _validator.Validate(
            stream,
            "fake.docx",
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            stream.Length);

        var ex = act.Should().Throw<BadRequestException>().Which;
        ex.Code.Should().Be("INVALID_EXAM_FILE");
    }

    [Fact]
    public void Validate_FakeDocx_MissingDocumentXml_ShouldThrowInvalidExamFile()
    {
        using var stream = CreateDocxStream(includeContentTypes: true, includeDocumentXml: false);

        var act = () => _validator.Validate(
            stream,
            "fake.docx",
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            stream.Length);

        var ex = act.Should().Throw<BadRequestException>().Which;
        ex.Code.Should().Be("INVALID_EXAM_FILE");
    }

    private static MemoryStream CreateValidPdfStream()
    {
        var content = "%PDF-1.4\n1 0 obj<</Type/Catalog>>endobj\nxref\n0 1\ntrailer<</Root 1 0 R>>\nstartxref\n9\n%%EOF";
        return new MemoryStream(Encoding.ASCII.GetBytes(content));
    }

    private static MemoryStream CreateValidDocxStream()
    {
        return CreateDocxStream(includeContentTypes: true, includeDocumentXml: true);
    }

    private static MemoryStream CreateDocxStream(bool includeContentTypes, bool includeDocumentXml)
    {
        var memoryStream = new MemoryStream();
        using (var archive = new ZipArchive(memoryStream, ZipArchiveMode.Create, leaveOpen: true))
        {
            if (includeContentTypes)
            {
                var entry = archive.CreateEntry("[Content_Types].xml");
                using var writer = new StreamWriter(entry.Open());
                writer.Write("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Types></Types>");
            }

            if (includeDocumentXml)
            {
                var entry = archive.CreateEntry("word/document.xml");
                using var writer = new StreamWriter(entry.Open());
                writer.Write("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><w:document></w:document>");
            }
        }

        memoryStream.Position = 0;
        return memoryStream;
    }
}

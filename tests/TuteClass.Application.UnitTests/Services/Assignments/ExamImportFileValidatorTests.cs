using System.IO.Compression;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Options;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Application.Services.Assignments.Validators;

namespace TuteClass.Application.UnitTests.Services.Assignments;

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
    public void Validate_ValidPdfWithMimeParameters_ShouldSucceedAndRestorePosition()
    {
        using var stream = CreateValidPdfStream();
        stream.Position = 3;

        var act = () => _validator.Validate(
            stream,
            "sample.pdf",
            "application/pdf; charset=binary",
            stream.Length);

        act.Should().NotThrow();
        stream.Position.Should().Be(3);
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
    public void Validate_ValidPptx_ShouldSucceed()
    {
        using var stream = CreateOoxmlStream("ppt/presentation.xml");

        var act = () => _validator.Validate(
            stream,
            "slides.pptx",
            "application/vnd.openxmlformats-officedocument.presentationml.presentation",
            stream.Length);

        act.Should().NotThrow();
    }

    [Fact]
    public void Validate_ValidOdt_ShouldSucceed()
    {
        using var stream = CreateOdtStream();

        var act = () => _validator.Validate(
            stream,
            "exam.odt",
            "application/vnd.oasis.opendocument.text",
            stream.Length);

        act.Should().NotThrow();
    }

    [Fact]
    public void Validate_ValidDoc_ShouldSucceed()
    {
        using var stream = new MemoryStream([0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1]);

        var act = () => _validator.Validate(
            stream,
            "legacy.doc",
            "application/msword",
            stream.Length);

        act.Should().NotThrow();
    }

    [Fact]
    public void Validate_ValidWpd_ShouldSucceed()
    {
        using var stream = new MemoryStream("WPD"u8.ToArray());

        var act = () => _validator.Validate(
            stream,
            "exam.wpd",
            "application/vnd.wordperfect",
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

    [Fact]
    public void Validate_NonSeekableStream_ShouldRejectBeforeReading()
    {
        using var stream = new NonSeekableReadStream("%PDF-1.4"u8.ToArray());

        var act = () => _validator.Validate(stream, "sample.pdf", "application/pdf", stream.Length);

        var ex = act.Should().Throw<BadRequestException>().Which;
        ex.Code.Should().Be("UNSUPPORTED_EXAM_FILE_STREAM");
        stream.BytesRead.Should().Be(0);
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

    [Fact]
    public void Validate_MissingMimeType_ShouldThrowUnsupportedExamFileType()
    {
        using var stream = CreateValidPdfStream();

        var act = () => _validator.Validate(stream, "test.pdf", string.Empty, stream.Length);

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

    [Fact]
    public void Validate_DocxWithEmptyRequiredXmlPart_ShouldThrowInvalidExamFile()
    {
        using var stream = CreateDocxStreamWithContents(
            string.Empty,
            ValidDocumentXml);

        var act = () => _validator.Validate(
            stream,
            "fake.docx",
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            stream.Length);

        var ex = act.Should().Throw<BadRequestException>().Which;
        ex.Code.Should().Be("INVALID_EXAM_FILE");
    }

    [Fact]
    public void Validate_DocxExceedingConfiguredEntryCount_ShouldThrowInvalidExamFile()
    {
        var validator = new ExamImportFileValidator(Options.Create(new ExamImportOptions
        {
            MaxFileSizeMb = 50,
            MaxDocxEntryCount = 1,
            MaxDocxUncompressedSizeMb = 100,
            MaxDocxXmlPartSizeBytes = 5 * 1024 * 1024
        }));
        using var stream = CreateValidDocxStream();

        var act = () => validator.Validate(
            stream,
            "sample.docx",
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            stream.Length);

        var ex = act.Should().Throw<BadRequestException>().Which;
        ex.Code.Should().Be("INVALID_EXAM_FILE");
    }

    [Fact]
    public void Validate_DocxExceedingUncompressedLimit_ShouldRejectZipBombShape()
    {
        var validator = new ExamImportFileValidator(Options.Create(new ExamImportOptions
        {
            MaxFileSizeMb = 50,
            MaxDocxEntryCount = 10,
            MaxDocxUncompressedSizeMb = 1,
            MaxDocxXmlPartSizeBytes = 5 * 1024 * 1024
        }));
        using var stream = CreateDocxWithCompressiblePadding(1_100_000);

        var act = () => validator.Validate(
            stream,
            "bomb.docx",
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            stream.Length);

        var ex = act.Should().Throw<BadRequestException>().Which;
        ex.Code.Should().Be("INVALID_EXAM_FILE");
    }

    [Fact]
    public void Validate_DocxXmlWithDtd_ShouldRejectExternalEntityShape()
    {
        const string contentTypesWithDtd =
            "<?xml version=\"1.0\"?><!DOCTYPE Types [<!ENTITY value \"unsafe\">]><Types>&value;</Types>";
        using var stream = CreateDocxStreamWithContents(contentTypesWithDtd, ValidDocumentXml);

        var act = () => _validator.Validate(
            stream,
            "unsafe.docx",
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            stream.Length);

        var ex = act.Should().Throw<BadRequestException>().Which;
        ex.Code.Should().Be("INVALID_EXAM_FILE");
    }

    private const string ValidContentTypesXml =
        "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"></Types>";

    private const string ValidDocumentXml =
        "<?xml version=\"1.0\" encoding=\"UTF-8\"?><w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body /></w:document>";

    private static MemoryStream CreateValidPdfStream()
    {
        var content = "%PDF-1.4\n1 0 obj<</Type/Catalog>>endobj\nxref\n0 1\ntrailer<</Root 1 0 R>>\nstartxref\n9\n%%EOF";
        return new MemoryStream(Encoding.ASCII.GetBytes(content));
    }

    private static MemoryStream CreateValidDocxStream()
    {
        return CreateDocxStream(includeContentTypes: true, includeDocumentXml: true);
    }

    private static MemoryStream CreateOoxmlStream(string documentEntry)
    {
        var memoryStream = new MemoryStream();
        using (var archive = new ZipArchive(memoryStream, ZipArchiveMode.Create, leaveOpen: true))
        {
            var contentTypes = archive.CreateEntry("[Content_Types].xml");
            using (var writer = new StreamWriter(contentTypes.Open()))
            {
                writer.Write(ValidContentTypesXml);
            }

            var entry = archive.CreateEntry(documentEntry);
            using var documentWriter = new StreamWriter(entry.Open());
            documentWriter.Write("<root />");
        }

        memoryStream.Position = 0;
        return memoryStream;
    }

    private static MemoryStream CreateOdtStream()
    {
        var memoryStream = new MemoryStream();
        using (var archive = new ZipArchive(memoryStream, ZipArchiveMode.Create, leaveOpen: true))
        {
            var mime = archive.CreateEntry("mimetype");
            using var writer = new StreamWriter(mime.Open());
            writer.Write("application/vnd.oasis.opendocument.text");
        }

        memoryStream.Position = 0;
        return memoryStream;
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
                writer.Write(ValidContentTypesXml);
            }

            if (includeDocumentXml)
            {
                var entry = archive.CreateEntry("word/document.xml");
                using var writer = new StreamWriter(entry.Open());
                writer.Write(ValidDocumentXml);
            }
        }

        memoryStream.Position = 0;
        return memoryStream;
    }

    private static MemoryStream CreateDocxStreamWithContents(string contentTypesXml, string documentXml)
    {
        var memoryStream = new MemoryStream();
        using (var archive = new ZipArchive(memoryStream, ZipArchiveMode.Create, leaveOpen: true))
        {
            var contentTypesEntry = archive.CreateEntry("[Content_Types].xml");
            using (var writer = new StreamWriter(contentTypesEntry.Open()))
            {
                writer.Write(contentTypesXml);
            }

            var documentEntry = archive.CreateEntry("word/document.xml");
            using var documentWriter = new StreamWriter(documentEntry.Open());
            documentWriter.Write(documentXml);
        }

        memoryStream.Position = 0;
        return memoryStream;
    }

    private static MemoryStream CreateDocxWithCompressiblePadding(int paddingBytes)
    {
        var memoryStream = CreateValidDocxStream();
        using (var archive = new ZipArchive(memoryStream, ZipArchiveMode.Update, leaveOpen: true))
        {
            var paddingEntry = archive.CreateEntry("word/media/padding.bin", CompressionLevel.SmallestSize);
            using var paddingStream = paddingEntry.Open();
            var chunk = new byte[64 * 1024];
            var remaining = paddingBytes;
            while (remaining > 0)
            {
                var count = Math.Min(chunk.Length, remaining);
                paddingStream.Write(chunk, 0, count);
                remaining -= count;
            }
        }

        memoryStream.Position = 0;
        return memoryStream;
    }

    private sealed class NonSeekableReadStream(byte[] content) : Stream
    {
        private readonly MemoryStream _inner = new(content, writable: false);

        public int BytesRead { get; private set; }
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => _inner.Length;
        public override long Position
        {
            get => _inner.Position;
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            var read = _inner.Read(buffer, offset, count);
            BytesRead += read;
            return read;
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}

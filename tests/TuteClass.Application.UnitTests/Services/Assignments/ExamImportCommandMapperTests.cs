using System.Text.Json;
using FluentAssertions;
using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Application.Services.Assignments.Models.AiContracts;
using TuteClass.Domain.Entities.Assignments;

namespace TuteClass.Application.UnitTests.Services.Assignments;

public sealed class ExamImportCommandMapperTests
{
    private static readonly DateTime RequestedAtUtc =
        new(2026, 8, 26, 3, 4, 5, DateTimeKind.Utc);

    [Fact]
    public void ToAiCommand_Pdf_MapsExactAiV1Contract()
    {
        var messageId = Guid.NewGuid();
        var job = CreateJob("survey.pdf");

        var command = ExamImportCommandMapper.ToAiCommand(
            job,
            messageId,
            "application/pdf",
            RequestedAtUtc);

        command.SchemaVersion.Should().Be(1);
        command.MessageId.Should().Be(messageId);
        command.JobId.Should().Be(job.JobId);
        command.JobType.Should().Be("ai.exam.import");
        command.CorrelationId.Should().Be(job.JobId.ToString());
        command.RequestedAt.Should().Be(RequestedAtUtc);
        command.RequestedAt.Kind.Should().Be(DateTimeKind.Utc);
        command.DocumentId.Should().Be(job.DocumentId);
        command.TenantId.Should().Be(job.TeacherId);
        command.SourceType.Should().Be("pdf");
        command.OriginalFileName.Should().Be("survey.pdf");
        command.Source.Should().BeEquivalentTo(new ExamImportObjectStorageReference(
            Key: job.OriginalKey!,
            Bucket: job.OriginalBucket,
            ETag: null,
            ContentType: "application/pdf"));
    }

    [Fact]
    public void Serialize_EmitsOnlyExactCamelCaseAiV1Fields()
    {
        var messageId = Guid.NewGuid();
        var job = CreateJob("survey.pdf");
        var command = ExamImportCommandMapper.ToAiCommand(
            job,
            messageId,
            "application/pdf",
            RequestedAtUtc);

        var json = ExamImportAiContract.Serialize(command);
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;

        root.EnumerateObject().Select(property => property.Name).Should().BeEquivalentTo(
            "schemaVersion",
            "messageId",
            "jobId",
            "jobType",
            "correlationId",
            "requestedAt",
            "documentId",
            "tenantId",
            "source",
            "sourceType",
            "originalFileName");

        root.GetProperty("schemaVersion").GetInt32().Should().Be(1);
        root.GetProperty("messageId").GetGuid().Should().Be(messageId);
        root.GetProperty("jobId").GetGuid().Should().Be(job.JobId);
        root.GetProperty("jobType").GetString().Should().Be("ai.exam.import");
        root.GetProperty("correlationId").GetString().Should().Be(job.JobId.ToString());
        root.GetProperty("requestedAt").GetDateTime().Should().Be(RequestedAtUtc);
        root.GetProperty("documentId").GetGuid().Should().Be(job.DocumentId);
        root.GetProperty("tenantId").GetGuid().Should().Be(job.TeacherId);
        root.GetProperty("sourceType").GetString().Should().Be("pdf");
        root.GetProperty("originalFileName").GetString().Should().Be("survey.pdf");

        var source = root.GetProperty("source");
        source.EnumerateObject().Select(property => property.Name).Should().BeEquivalentTo(
            "key",
            "bucket",
            "contentType");
        source.GetProperty("key").GetString().Should().Be(job.OriginalKey);
        source.GetProperty("bucket").GetString().Should().Be(job.OriginalBucket);
        source.GetProperty("contentType").GetString().Should().Be("application/pdf");

        root.TryGetProperty("SchemaVersion", out _).Should().BeFalse();
        root.TryGetProperty("contractVersion", out _).Should().BeFalse();
        root.TryGetProperty("examName", out _).Should().BeFalse();
        root.TryGetProperty("subjectId", out _).Should().BeFalse();
        root.TryGetProperty("gradeId", out _).Should().BeFalse();
        root.TryGetProperty("sessionId", out _).Should().BeFalse();
        source.TryGetProperty("originalFileName", out _).Should().BeFalse();
        source.TryGetProperty("etag", out _).Should().BeFalse();
    }

    [Theory]
    [InlineData("math.docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document", "docx")]
    [InlineData("MATH.DOCX", "application/vnd.openxmlformats-officedocument.wordprocessingml.document", "docx")]
    [InlineData("math.pdf", "application/pdf", "pdf")]
    [InlineData("slides.pptx", "application/vnd.openxmlformats-officedocument.presentationml.presentation", "pptx")]
    [InlineData("legacy.doc", "application/msword", "doc")]
    [InlineData("paper.wpd", "application/vnd.wordperfect", "wpd")]
    [InlineData("notes.odt", "application/vnd.oasis.opendocument.text", "odt")]
    public void ToAiCommand_MapsSourceTypeFromValidatedExtension(
        string fileName,
        string contentType,
        string expectedSourceType)
    {
        var command = ExamImportCommandMapper.ToAiCommand(
            CreateJob(fileName),
            Guid.NewGuid(),
            contentType,
            RequestedAtUtc);

        command.SourceType.Should().Be(expectedSourceType);
        command.Source.ContentType.Should().Be(contentType);
        command.OriginalFileName.Should().Be(fileName);
    }

    [Fact]
    public void ToAiCommand_MissingDocumentId_RejectsDispatch()
    {
        var job = CreateJob("survey.pdf");
        job.DocumentId = Guid.Empty;

        var act = () => ExamImportCommandMapper.ToAiCommand(
            job,
            Guid.NewGuid(),
            "application/pdf",
            RequestedAtUtc);

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*document ID*");
    }

    [Theory]
    [InlineData(null, "imports/job/original/source.pdf", "original bucket")]
    [InlineData("exam-bucket", null, "original key")]
    public void ToAiCommand_MissingStorageReference_RejectsDispatch(
        string? bucket,
        string? key,
        string expectedMessage)
    {
        var job = CreateJob("survey.pdf");
        job.OriginalBucket = bucket;
        job.OriginalKey = key;

        var act = () => ExamImportCommandMapper.ToAiCommand(
            job,
            Guid.NewGuid(),
            "application/pdf",
            RequestedAtUtc);

        act.Should().Throw<InvalidOperationException>()
            .WithMessage($"*{expectedMessage}*");
    }

    [Fact]
    public void ToAiCommand_UnsupportedSourceType_RejectsDispatch()
    {
        var act = () => ExamImportCommandMapper.ToAiCommand(
            CreateJob("survey.txt"),
            Guid.NewGuid(),
            "text/plain",
            RequestedAtUtc);

        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*source type is not supported*");
    }

    private static ExamImportJob CreateJob(string originalFileName)
    {
        var jobId = Guid.NewGuid();
        return new ExamImportJob
        {
            JobId = jobId,
            DocumentId = Guid.NewGuid(),
            TeacherId = Guid.NewGuid(),
            ExamName = "Đề thi khảo sát chất lượng",
            SubjectId = Guid.NewGuid(),
            GradeId = "Grade10",
            SessionId = Guid.NewGuid(),
            OriginalFileName = originalFileName,
            OriginalBucket = "exam-bucket",
            OriginalKey = $"imports/{jobId}/original/source{Path.GetExtension(originalFileName).ToLowerInvariant()}"
        };
    }
}

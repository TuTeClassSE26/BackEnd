using FluentAssertions;
using TuteClass.Application.Services.ExamImports.Mappers;
using TuteClass.Domain.Entities.ExamImports;

namespace TuteClass.Application.UnitTests.Services.ExamImports;

public sealed class ExamImportCommandMapperTests
{
    [Fact]
    public void ToAiCommand_MapsAllFieldsCorrectly()
    {
        var jobId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var subjectId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();

        var job = new ExamImportJob
        {
            JobId = jobId,
            TeacherId = teacherId,
            ExamName = "Đề thi khảo sát chất lượng",
            SubjectId = subjectId,
            GradeId = "Grade10",
            SessionId = sessionId,
            OriginalFileName = "survey.pdf",
            OriginalBucket = "exam-bucket",
            OriginalKey = $"imports/{jobId}/original/source.pdf"
        };

        var command = ExamImportCommandMapper.ToAiCommand(job, "application/pdf");

        command.Should().NotBeNull();
        command.MessageId.Should().NotBeNullOrWhiteSpace();
        command.CorrelationId.Should().Be(jobId.ToString());
        command.JobId.Should().Be(jobId);
        command.ExamName.Should().Be("Đề thi khảo sát chất lượng");
        command.SubjectId.Should().Be(subjectId);
        command.GradeId.Should().Be("Grade10");
        command.SessionId.Should().Be(sessionId);
        command.ContractVersion.Should().Be("1.0");

        command.Source.Should().NotBeNull();
        command.Source.Bucket.Should().Be("exam-bucket");
        command.Source.Key.Should().Be($"imports/{jobId}/original/source.pdf");
        command.Source.ContentType.Should().Be("application/pdf");
        command.Source.OriginalFileName.Should().Be("survey.pdf");
    }

    [Fact]
    public void ToAiCommand_DocxContentType_MappedCorrectly()
    {
        var job = new ExamImportJob
        {
            JobId = Guid.NewGuid(),
            ExamName = "Đề Toán 12",
            SubjectId = Guid.NewGuid(),
            GradeId = "Grade12",
            SessionId = Guid.NewGuid(),
            OriginalFileName = "math.docx",
            OriginalBucket = "exam-bucket",
            OriginalKey = "imports/123/original/source.docx"
        };

        var command = ExamImportCommandMapper.ToAiCommand(
            job,
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document");

        command.Source.ContentType.Should().Be("application/vnd.openxmlformats-officedocument.wordprocessingml.document");
    }
}

using TuteClass.Application.Services.ExamImports.Models.AiContracts;
using TuteClass.Domain.Entities.ExamImports;

namespace TuteClass.Application.Services.ExamImports.Mappers;

public static class ExamImportCommandMapper
{
    public static ExamImportAiCommand ToAiCommand(ExamImportJob job, string contentType)
    {
        ArgumentNullException.ThrowIfNull(job);

        var bucket = job.OriginalBucket ?? string.Empty;
        var key = job.OriginalKey ?? string.Empty;

        return new ExamImportAiCommand(
            MessageId: Guid.NewGuid().ToString(),
            CorrelationId: job.JobId.ToString(),
            JobId: job.JobId,
            DocumentId: job.DocumentId,
            ExamName: job.ExamName,
            SubjectId: job.SubjectId,
            GradeId: job.GradeId,
            SessionId: job.SessionId,
            Source: new ExamImportSourceDocument(
                Bucket: bucket,
                Key: key,
                ContentType: contentType,
                OriginalFileName: job.OriginalFileName),
            ContractVersion: "1.0",
            Timestamp: DateTime.UtcNow);
    }
}

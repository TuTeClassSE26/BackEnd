using TuteClass.Application.Services.ExamImports.Models.AiContracts;
using TuteClass.Domain.Entities.ExamImports;

namespace TuteClass.Application.Services.ExamImports.Mappers;

public static class ExamImportCommandMapper
{
    public static ExamImportAiCommand ToAiCommand(
        ExamImportJob job,
        Guid messageId,
        string contentType,
        DateTime requestedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(job);

        if (job.DocumentId == Guid.Empty)
        {
            throw new InvalidOperationException("Exam import job must have a document ID before dispatch.");
        }

        var bucket = !string.IsNullOrWhiteSpace(job.OriginalBucket)
            ? job.OriginalBucket
            : throw new InvalidOperationException("Exam import job must have an original bucket before dispatch.");
        var key = !string.IsNullOrWhiteSpace(job.OriginalKey)
            ? job.OriginalKey
            : throw new InvalidOperationException("Exam import job must have an original key before dispatch.");
        var sourceType = Path.GetExtension(job.OriginalFileName).ToLowerInvariant() switch
        {
            ".pdf" => "pdf",
            ".docx" => "docx",
            _ => throw new InvalidOperationException("Exam import source type is not supported.")
        };

        return new ExamImportAiCommand(
            SchemaVersion: ExamImportAiContract.SchemaVersion,
            MessageId: messageId,
            JobId: job.JobId,
            JobType: ExamImportAiContract.JobType,
            CorrelationId: job.JobId.ToString(),
            RequestedAt: DateTime.SpecifyKind(requestedAtUtc, DateTimeKind.Utc),
            DocumentId: job.DocumentId,
            TenantId: job.TeacherId,
            Source: new ExamImportObjectStorageReference(
                Key: key,
                Bucket: bucket,
                ETag: null,
                ContentType: contentType),
            SourceType: sourceType,
            OriginalFileName: job.OriginalFileName);
    }
}

using TuteClass.Domain.Common;
using TuteClass.Domain.Entities.Schedules;
using TuteClass.Domain.Entities.Subjects;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;

namespace TuteClass.Domain.Entities.ExamImports;

public class ExamImportJob : AuditableEntity
{
    public Guid JobId { get; set; } = Guid.NewGuid();

    public Guid? DocumentId { get; set; }

    public Guid TeacherId { get; set; }

    public string ExamName { get; set; } = string.Empty;

    public Guid SubjectId { get; set; }

    public string GradeId { get; set; } = string.Empty;

    public Guid SessionId { get; set; }

    public string OriginalFileName { get; set; } = string.Empty;

    public string? OriginalBucket { get; set; }

    public string? OriginalKey { get; set; }

    public string? PreviewBucket { get; set; }

    public string? PreviewKey { get; set; }

    public string? ResultBucket { get; set; }

    public string? ResultKey { get; set; }

    public ExamImportStatus Status { get; set; } = ExamImportStatus.Queued;

    public int Progress { get; set; }

    public string? CurrentStage { get; set; } = "Queued";

    public string? ErrorCode { get; set; }

    public string? ErrorMessage { get; set; }

    public DateTime? CompletedAt { get; set; }

    public TeacherProfile Teacher { get; set; } = null!;

    public Subject Subject { get; set; } = null!;

    public ClassSession Session { get; set; } = null!;

    public bool CanTransitionTo(ExamImportStatus targetStatus)
    {
        if (Status == targetStatus) return true;

        return (Status, targetStatus) switch
        {
            (ExamImportStatus.Queued, ExamImportStatus.Uploading) => true,
            (ExamImportStatus.Queued, ExamImportStatus.Processing) => true,
            (ExamImportStatus.Queued, ExamImportStatus.Failed) => true,

            (ExamImportStatus.Uploading, ExamImportStatus.Processing) => true,
            (ExamImportStatus.Uploading, ExamImportStatus.Failed) => true,

            (ExamImportStatus.Processing, ExamImportStatus.ReviewRequired) => true,
            (ExamImportStatus.Processing, ExamImportStatus.Failed) => true,

            (ExamImportStatus.ReviewRequired, ExamImportStatus.Verified) => true,
            (ExamImportStatus.ReviewRequired, ExamImportStatus.Failed) => true,

            (ExamImportStatus.Verified, ExamImportStatus.Published) => true,
            (ExamImportStatus.Verified, ExamImportStatus.Failed) => true,

            _ => false
        };
    }

    public void TransitionTo(ExamImportStatus newStatus, string? stage = null, int? progress = null)
    {
        if (!CanTransitionTo(newStatus))
        {
            throw new InvalidOperationException(
                $"Không thể chuyển trạng thái ExamImportJob từ '{Status}' sang '{newStatus}'.");
        }

        Status = newStatus;
        if (stage is not null)
        {
            CurrentStage = stage;
        }

        if (progress.HasValue)
        {
            Progress = Math.Clamp(progress.Value, 0, 100);
        }

        if (newStatus is ExamImportStatus.Published or ExamImportStatus.Failed)
        {
            CompletedAt = DateTime.UtcNow;
        }
    }

    public void MarkAsUploading(string? bucket = null, string? key = null)
    {
        TransitionTo(ExamImportStatus.Uploading, stage: "Uploading", progress: 5);
        if (bucket is not null) OriginalBucket = bucket;
        if (key is not null) OriginalKey = key;
    }

    public void MarkAsProcessing(int progress = 20, string stage = "Processing")
    {
        TransitionTo(ExamImportStatus.Processing, stage: stage, progress: progress);
    }

    public void MarkAsReviewRequired(
        string? previewBucket = null,
        string? previewKey = null,
        string? resultBucket = null,
        string? resultKey = null)
    {
        TransitionTo(ExamImportStatus.ReviewRequired, stage: "ReviewRequired", progress: 80);
        if (previewBucket is not null) PreviewBucket = previewBucket;
        if (previewKey is not null) PreviewKey = previewKey;
        if (resultBucket is not null) ResultBucket = resultBucket;
        if (resultKey is not null) ResultKey = resultKey;
    }

    public void MarkAsVerified()
    {
        TransitionTo(ExamImportStatus.Verified, stage: "Verified", progress: 95);
    }

    public void MarkAsPublished()
    {
        TransitionTo(ExamImportStatus.Published, stage: "Published", progress: 100);
    }

    public void MarkAsFailed(string errorCode, string errorMessage)
    {
        TransitionTo(ExamImportStatus.Failed, stage: "Failed");
        ErrorCode = errorCode;
        ErrorMessage = errorMessage;
    }
}

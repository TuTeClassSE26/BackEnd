using TuteClass.Domain.Common;
using TuteClass.Domain.Entities.Schedules;
using TuteClass.Domain.Entities.Subjects;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;

namespace TuteClass.Domain.Entities.Assignments;

public class ExamImportJob : AuditableEntity
{
    public Guid JobId { get; set; } = Guid.NewGuid();

    public Guid DocumentId { get; set; } = Guid.NewGuid();

    public Guid TeacherId { get; set; }

    public string ExamName { get; set; } = string.Empty;

    public Guid SubjectId { get; set; }

    public string GradeId { get; set; } = string.Empty;

    public Guid SessionId { get; set; }

    public string OriginalFileName { get; set; } = string.Empty;

    public ExamImportSource Source { get; set; } = ExamImportSource.File;

    public string? OriginalBucket { get; set; }

    public string? OriginalKey { get; set; }

    public string? PreviewBucket { get; set; }

    public string? PreviewKey { get; set; }

    public string? ResultBucket { get; set; }

    public string? ResultKey { get; set; }

    public ExamImportStatus Status { get; set; } = ExamImportStatus.Queued;

    public int Progress { get; set; }

    public string? CurrentStage { get; set; } = "queued";

    public string? ErrorCode { get; set; }

    public string? ErrorMessage { get; set; }

    public DateTime? CompletedAt { get; set; }

    /// <summary>
    /// Provider-neutral optimistic concurrency token. The persistence layer refreshes it
    /// for every update so stale RabbitMQ deliveries cannot overwrite a newer job state.
    /// </summary>
    public Guid ConcurrencyToken { get; set; } = Guid.NewGuid();

    /// <summary>
    /// The published AssignmentId once the job has been verified and published.
    /// </summary>
    public Guid? AssignmentId { get; set; }

    public Guid? TextbookSeriesId { get; set; }

    /// <summary>Kế hoạch slot của đề AI: sequence, knowledgeNodeId, cognitiveLevel.</summary>
    public string? QuestionPlanJson { get; set; }

    /// <summary>Cảnh báo cả đề khi không gắn được thẻ cho đề tải lên.</summary>
    public string? TaggingWarning { get; set; }

    public TeacherProfile Teacher { get; set; } = null!;

    public Subject Subject { get; set; } = null!;

    public ClassSession Session { get; set; } = null!;

    public ICollection<ExamImportQuestionCorrection> Corrections { get; set; } = [];

    public ICollection<ExamImportQuestionAiEdit> AiEdits { get; set; } = [];

    public bool CanTransitionTo(ExamImportStatus targetStatus)
    {
        if (Status == targetStatus) return true;

        return (Status, targetStatus) switch
        {
            (ExamImportStatus.Queued, ExamImportStatus.Uploading) => true,
            (ExamImportStatus.Queued, ExamImportStatus.Processing) => true,
            (ExamImportStatus.Queued, ExamImportStatus.Failed) => true,

            (ExamImportStatus.Uploading, ExamImportStatus.Queued) => true,
            (ExamImportStatus.Uploading, ExamImportStatus.Processing) => true,
            (ExamImportStatus.Uploading, ExamImportStatus.Failed) => true,

            (ExamImportStatus.Processing, ExamImportStatus.ReviewRequired) => true,
            (ExamImportStatus.Processing, ExamImportStatus.Failed) => true,

            (ExamImportStatus.ReviewRequired, ExamImportStatus.Verified) => true,
            (ExamImportStatus.Verified, ExamImportStatus.ReviewRequired) => true,
            (ExamImportStatus.Verified, ExamImportStatus.Published) => true,
            (ExamImportStatus.Published, ExamImportStatus.ReviewRequired) => true,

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

        if (newStatus is ExamImportStatus.ReviewRequired or ExamImportStatus.Published or ExamImportStatus.Failed)
        {
            CompletedAt ??= DateTime.UtcNow;
        }
    }

    public void MarkAsUploading(string? bucket = null, string? key = null)
    {
        TransitionTo(ExamImportStatus.Uploading, stage: "uploading", progress: 5);
        if (bucket is not null) OriginalBucket = bucket;
        if (key is not null) OriginalKey = key;
    }

    public void MarkAsQueued(string bucket, string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bucket);
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        OriginalBucket = bucket;
        OriginalKey = key;
        TransitionTo(ExamImportStatus.Queued, stage: "queued", progress: 10);
    }

    public void MarkAsProcessing(int progress = 20, string stage = "processing")
    {
        TransitionTo(ExamImportStatus.Processing, stage: stage, progress: progress);
    }

    public void MarkAsReviewRequired(
        string? previewBucket = null,
        string? previewKey = null,
        string? resultBucket = null,
        string? resultKey = null)
    {
        TransitionTo(ExamImportStatus.ReviewRequired, stage: "reviewRequired", progress: 100);
        if (previewBucket is not null) PreviewBucket = previewBucket;
        if (previewKey is not null) PreviewKey = previewKey;
        if (resultBucket is not null) ResultBucket = resultBucket;
        if (resultKey is not null) ResultKey = resultKey;
    }

    public void MarkAsVerified()
    {
        TransitionTo(ExamImportStatus.Verified, stage: "verified", progress: 100);
    }

    public void MarkAsReopenedForReview()
    {
        TransitionTo(ExamImportStatus.ReviewRequired, stage: "reviewRequired", progress: 100);
    }

    public void MarkAsPublished()
    {
        TransitionTo(ExamImportStatus.Published, stage: "published", progress: 100);
    }

    public void MarkAsFailed(string errorCode, string errorMessage)
    {
        TransitionTo(ExamImportStatus.Failed, stage: "failed");
        ErrorCode = errorCode;
        ErrorMessage = errorMessage;
    }
}

using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.ExamImports.Models.AiContracts;
using TuteClass.Domain.Entities.ExamImports;
using TuteClass.Domain.Entities.Messaging;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.ExamImports;

public sealed class ExamImportEventService(
    IExamImportJobRepository examImportJobRepository,
    IProcessedEventRepository processedEventRepository,
    IUnitOfWork unitOfWork,
    ILogger<ExamImportEventService> logger) : IExamImportEventService
{
    private static readonly IReadOnlyDictionary<string, int> StageOrder =
        new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["downloading"] = 0,
            ["generatingPreview"] = 1,
            ["extracting"] = 2,
            ["processingFormulas"] = 3,
            ["normalizing"] = 4,
            ["evaluatingRisk"] = 5,
            ["resolvingStructure"] = 6,
            ["validating"] = 7,
            ["savingArtifacts"] = 8
        };

    public Task HandleProgressEventAsync(
        ExamImportProgressEvent evt,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(evt);
        ValidateBaseEvent(evt.SchemaVersion, evt.EventId, evt.JobId, evt.DocumentId, evt.OccurredAt);

        if (string.IsNullOrWhiteSpace(evt.Stage) || !StageOrder.ContainsKey(evt.Stage))
        {
            throw new ExamImportEventContractException("AI progress event contains an unknown stage.");
        }

        if (evt.ProgressPercent is < 0 or > 100)
        {
            throw new ExamImportEventContractException("AI progress percentage must be between 0 and 100.");
        }

        return ProcessEventAtomicallyAsync(
            evt.EventId,
            evt.JobId,
            evt.DocumentId,
            "PROGRESSED",
            job => ApplyProgress(job, evt),
            cancellationToken);
    }

    public Task HandleCompletedEventAsync(
        ExamImportCompletedEvent evt,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(evt);
        ValidateBaseEvent(evt.SchemaVersion, evt.EventId, evt.JobId, evt.DocumentId, evt.OccurredAt);

        if (!string.Equals(evt.Status, "reviewRequired", StringComparison.Ordinal) ||
            evt.Preview is null || evt.Result is null || evt.IssueSummary is null ||
            !IsValidArtifactReference(evt.Preview, evt.JobId, "preview.pdf", "application/pdf") ||
            !IsValidArtifactReference(evt.Result, evt.JobId, "result.json", "application/json") ||
            evt.IssueSummary.Low < 0 || evt.IssueSummary.Medium < 0 ||
            evt.IssueSummary.High < 0 || evt.IssueSummary.Critical < 0)
        {
            throw new ExamImportEventContractException("AI completed event contains invalid artifact references or status.");
        }

        return ProcessEventAtomicallyAsync(
            evt.EventId,
            evt.JobId,
            evt.DocumentId,
            "COMPLETED",
            job => ApplyCompleted(job, evt),
            cancellationToken);
    }

    public Task HandleFailedEventAsync(
        ExamImportFailedEvent evt,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(evt);
        ValidateBaseEvent(evt.SchemaVersion, evt.EventId, evt.JobId, evt.DocumentId, evt.OccurredAt);

        if (!string.Equals(evt.Status, "failed", StringComparison.Ordinal) ||
            string.IsNullOrWhiteSpace(evt.ErrorCode) ||
            string.IsNullOrWhiteSpace(evt.ErrorMessage))
        {
            throw new ExamImportEventContractException("AI failed event contains invalid error fields or status.");
        }

        return ProcessEventAtomicallyAsync(
            evt.EventId,
            evt.JobId,
            evt.DocumentId,
            "FAILED",
            job => ApplyFailed(job, evt),
            cancellationToken);
    }

    private async Task ProcessEventAtomicallyAsync(
        Guid eventId,
        Guid jobId,
        Guid documentId,
        string eventType,
        Func<ExamImportJob, bool> apply,
        CancellationToken cancellationToken)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        try
        {
            var eventIdText = eventId.ToString();
            if (await processedEventRepository.HasBeenProcessedAsync(eventIdText, cancellationToken))
            {
                await transaction.CommitAsync(cancellationToken);
                logger.LogInformation("AI event already processed: EventId={EventId}, JobId={JobId}", eventId, jobId);
                return;
            }

            var job = await examImportJobRepository.GetByIdAsync(
                jobId,
                asNoTracking: false,
                cancellationToken);

            if (job is not null)
            {
                if (job.DocumentId != documentId)
                {
                    throw new ExamImportEventContractException("AI event document ID does not match its import job.");
                }

                if (apply(job))
                {
                    examImportJobRepository.Update(job);
                }
            }
            else
            {
                logger.LogWarning("Received AI event for unknown JobId={JobId}, EventId={EventId}", jobId, eventId);
            }

            await processedEventRepository.AddAsync(new ProcessedEvent
            {
                EventId = eventIdText,
                JobId = jobId,
                EventType = eventType,
                ProcessedAt = DateTime.UtcNow
            }, cancellationToken);

            await unitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            logger.LogInformation(
                "AI event committed: EventId={EventId}, JobId={JobId}, EventType={EventType}",
                eventId,
                jobId,
                eventType);
        }
        catch (DuplicateProcessedEventException)
        {
            await SafeRollbackAsync(transaction, eventId, jobId);
            logger.LogInformation("Concurrent duplicate AI event ignored: EventId={EventId}, JobId={JobId}", eventId, jobId);
        }
        catch
        {
            await SafeRollbackAsync(transaction, eventId, jobId);
            throw;
        }
    }

    private static bool ApplyProgress(ExamImportJob job, ExamImportProgressEvent evt)
    {
        if (job.Status is ExamImportStatus.Failed or ExamImportStatus.ReviewRequired or
            ExamImportStatus.Verified or ExamImportStatus.Published)
        {
            return false;
        }

        var targetProgress = Math.Clamp(evt.ProgressPercent ?? job.Progress, 0, 99);
        var nextProgress = Math.Max(job.Progress, targetProgress);
        var currentStageRank = job.CurrentStage is not null && StageOrder.TryGetValue(job.CurrentStage, out var rank)
            ? rank
            : -1;
        var incomingStageRank = StageOrder[evt.Stage];
        var nextStage = incomingStageRank >= currentStageRank ? evt.Stage : job.CurrentStage ?? evt.Stage;

        if (job.Status is ExamImportStatus.Queued or ExamImportStatus.Uploading)
        {
            job.MarkAsProcessing(nextProgress, nextStage);
            return true;
        }

        if (nextProgress == job.Progress && string.Equals(nextStage, job.CurrentStage, StringComparison.Ordinal))
        {
            return false;
        }

        job.TransitionTo(ExamImportStatus.Processing, nextStage, nextProgress);
        return true;
    }

    private static bool ApplyCompleted(ExamImportJob job, ExamImportCompletedEvent evt)
    {
        if (job.Status is ExamImportStatus.ReviewRequired or ExamImportStatus.Verified or
            ExamImportStatus.Published or ExamImportStatus.Failed)
        {
            return false;
        }

        if (job.Status is ExamImportStatus.Queued or ExamImportStatus.Uploading)
        {
            job.MarkAsProcessing(Math.Max(job.Progress, 99), "savingArtifacts");
        }

        var previewBucket = evt.Preview.Bucket ?? job.OriginalBucket;
        var resultBucket = evt.Result.Bucket ?? job.OriginalBucket;
        job.MarkAsReviewRequired(previewBucket, evt.Preview.Key, resultBucket, evt.Result.Key);
        return true;
    }

    private static bool ApplyFailed(ExamImportJob job, ExamImportFailedEvent evt)
    {
        if (job.Status is not (ExamImportStatus.Queued or ExamImportStatus.Uploading or ExamImportStatus.Processing))
        {
            return false;
        }

        job.MarkAsFailed(
            ExamImportErrorSanitizer.SanitizeCode(evt.ErrorCode),
            ExamImportErrorSanitizer.SafeAiMessage(evt.ErrorMessage));
        return true;
    }

    private static void ValidateBaseEvent(
        int schemaVersion,
        Guid eventId,
        Guid jobId,
        Guid documentId,
        DateTime occurredAt)
    {
        if (schemaVersion != ExamImportAiContract.SchemaVersion ||
            eventId == Guid.Empty || jobId == Guid.Empty || documentId == Guid.Empty ||
            occurredAt == default)
        {
            throw new ExamImportEventContractException("AI event is missing required v1 contract fields.");
        }
    }

    private static bool IsValidArtifactReference(
        ExamImportObjectStorageReference reference,
        Guid jobId,
        string expectedFileName,
        string expectedContentType)
    {
        if (string.IsNullOrWhiteSpace(reference.Key) ||
            reference.Key.Length > 500 ||
            reference.Key.StartsWith('/') ||
            reference.Key.Contains('\\') ||
            reference.Key.Any(char.IsControl) ||
            (reference.Bucket is not null &&
             (string.IsNullOrWhiteSpace(reference.Bucket) || reference.Bucket.Length > 100)) ||
            (reference.ContentType is not null &&
             !string.Equals(reference.ContentType, expectedContentType, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        var segments = reference.Key.Split('/');
        return segments.All(segment => segment is not "" and not "." and not "..") &&
               segments.Any(segment => string.Equals(segment, jobId.ToString(), StringComparison.OrdinalIgnoreCase)) &&
               string.Equals(segments[^1], expectedFileName, StringComparison.Ordinal);
    }

    private async Task SafeRollbackAsync(
        IApplicationTransaction transaction,
        Guid eventId,
        Guid jobId)
    {
        try
        {
            await transaction.RollbackAsync(CancellationToken.None);
        }
        catch (Exception rollbackException)
        {
            logger.LogError(
                rollbackException,
                "Failed to roll back AI event transaction: EventId={EventId}, JobId={JobId}",
                eventId,
                jobId);
        }
    }
}

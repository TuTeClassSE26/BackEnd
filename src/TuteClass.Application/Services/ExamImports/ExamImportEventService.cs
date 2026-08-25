using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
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
    public async Task HandleProgressEventAsync(
        ExamImportProgressEvent evt,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(evt);

        if (string.IsNullOrWhiteSpace(evt.EventId))
        {
            logger.LogWarning("Discarding progress event with empty EventId for JobId={JobId}", evt.JobId);
            return;
        }

        if (await processedEventRepository.HasBeenProcessedAsync(evt.EventId, cancellationToken))
        {
            logger.LogInformation("Progress event already processed: EventId={EventId}, JobId={JobId}", evt.EventId, evt.JobId);
            return;
        }

        var job = await examImportJobRepository.GetByIdAsync(evt.JobId, asNoTracking: false, cancellationToken);
        if (job is null)
        {
            logger.LogWarning("Received progress event for unknown or deleted JobId={JobId}, EventId={EventId}", evt.JobId, evt.EventId);
            return;
        }

        // Do not alter terminal states or review states
        if (job.Status is ExamImportStatus.Failed or ExamImportStatus.ReviewRequired or ExamImportStatus.Verified or ExamImportStatus.Published)
        {
            logger.LogInformation("Job {JobId} is already in state {Status}. Ignoring progress event {EventId}", job.JobId, job.Status, evt.EventId);
            return;
        }

        // Transition from Queued/Uploading to Processing if needed
        if (job.Status is ExamImportStatus.Queued or ExamImportStatus.Uploading)
        {
            job.Status = ExamImportStatus.Processing;
        }

        // Monotonically increase progress
        var targetProgress = Math.Clamp(evt.Progress, 0, 99);
        if (targetProgress > job.Progress)
        {
            job.Progress = targetProgress;
        }

        if (!string.IsNullOrWhiteSpace(evt.CurrentStage))
        {
            job.CurrentStage = evt.CurrentStage;
        }

        var processedEvent = new ProcessedEvent
        {
            EventId = evt.EventId,
            JobId = evt.JobId,
            EventType = "PROGRESS",
            ProcessedAt = DateTime.UtcNow
        };

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        try
        {
            await examImportJobRepository.UpdateAsync(job, cancellationToken);
            await processedEventRepository.AddAsync(processedEvent, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            logger.LogInformation("Updated progress for JobId={JobId}: Progress={Progress}%, Stage={Stage}", job.JobId, job.Progress, job.CurrentStage);
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync(cancellationToken);
            logger.LogError(ex, "Transaction failed when saving progress event {EventId} for JobId={JobId}", evt.EventId, evt.JobId);
            throw;
        }
    }

    public async Task HandleCompletedEventAsync(
        ExamImportCompletedEvent evt,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(evt);

        if (string.IsNullOrWhiteSpace(evt.EventId))
        {
            logger.LogWarning("Discarding completed event with empty EventId for JobId={JobId}", evt.JobId);
            return;
        }

        if (await processedEventRepository.HasBeenProcessedAsync(evt.EventId, cancellationToken))
        {
            logger.LogInformation("Completed event already processed: EventId={EventId}, JobId={JobId}", evt.EventId, evt.JobId);
            return;
        }

        var job = await examImportJobRepository.GetByIdAsync(evt.JobId, asNoTracking: false, cancellationToken);
        if (job is null)
        {
            logger.LogWarning("Received completed event for unknown or deleted JobId={JobId}, EventId={EventId}", evt.JobId, evt.EventId);
            return;
        }

        // AI completion transitions to REVIEW_REQUIRED only. Cannot override Verified/Published.
        if (job.Status is ExamImportStatus.Verified or ExamImportStatus.Published or ExamImportStatus.Failed)
        {
            logger.LogInformation("Job {JobId} is already in state {Status}. Ignoring completed event {EventId}", job.JobId, job.Status, evt.EventId);
            return;
        }

        if (!string.IsNullOrWhiteSpace(evt.PreviewBucket)) job.PreviewBucket = evt.PreviewBucket;
        if (!string.IsNullOrWhiteSpace(evt.PreviewKey)) job.PreviewKey = evt.PreviewKey;
        if (!string.IsNullOrWhiteSpace(evt.ResultBucket)) job.ResultBucket = evt.ResultBucket;
        if (!string.IsNullOrWhiteSpace(evt.ResultKey)) job.ResultKey = evt.ResultKey;

        job.Status = ExamImportStatus.ReviewRequired;
        job.CurrentStage = "ReviewRequired";
        job.Progress = 100;
        job.CompletedAt = DateTime.UtcNow;

        var processedEvent = new ProcessedEvent
        {
            EventId = evt.EventId,
            JobId = evt.JobId,
            EventType = "COMPLETED",
            ProcessedAt = DateTime.UtcNow
        };

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        try
        {
            await examImportJobRepository.UpdateAsync(job, cancellationToken);
            await processedEventRepository.AddAsync(processedEvent, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            logger.LogInformation("JobId={JobId} transitioned to REVIEW_REQUIRED after AI processing completed.", job.JobId);
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync(cancellationToken);
            logger.LogError(ex, "Transaction failed when saving completed event {EventId} for JobId={JobId}", evt.EventId, evt.JobId);
            throw;
        }
    }

    public async Task HandleFailedEventAsync(
        ExamImportFailedEvent evt,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(evt);

        if (string.IsNullOrWhiteSpace(evt.EventId))
        {
            logger.LogWarning("Discarding failed event with empty EventId for JobId={JobId}", evt.JobId);
            return;
        }

        if (await processedEventRepository.HasBeenProcessedAsync(evt.EventId, cancellationToken))
        {
            logger.LogInformation("Failed event already processed: EventId={EventId}, JobId={JobId}", evt.EventId, evt.JobId);
            return;
        }

        var job = await examImportJobRepository.GetByIdAsync(evt.JobId, asNoTracking: false, cancellationToken);
        if (job is null)
        {
            logger.LogWarning("Received failed event for unknown or deleted JobId={JobId}, EventId={EventId}", evt.JobId, evt.EventId);
            return;
        }

        if (job.Status is ExamImportStatus.Published)
        {
            logger.LogInformation("Job {JobId} is already PUBLISHED. Ignoring failed event {EventId}", job.JobId, evt.EventId);
            return;
        }

        var sanitizedMessage = SanitizeErrorMessage(evt.ErrorMessage);
        var errorCode = string.IsNullOrWhiteSpace(evt.ErrorCode) ? "AI_PROCESSING_ERROR" : evt.ErrorCode;

        job.MarkAsFailed(errorCode, sanitizedMessage);

        var processedEvent = new ProcessedEvent
        {
            EventId = evt.EventId,
            JobId = evt.JobId,
            EventType = "FAILED",
            ProcessedAt = DateTime.UtcNow
        };

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        try
        {
            await examImportJobRepository.UpdateAsync(job, cancellationToken);
            await processedEventRepository.AddAsync(processedEvent, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            logger.LogInformation("JobId={JobId} marked as FAILED with ErrorCode={ErrorCode}", job.JobId, errorCode);
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync(cancellationToken);
            logger.LogError(ex, "Transaction failed when saving failed event {EventId} for JobId={JobId}", evt.EventId, evt.JobId);
            throw;
        }
    }

    private static string SanitizeErrorMessage(string? rawMessage)
    {
        if (string.IsNullOrWhiteSpace(rawMessage))
        {
            return "Đã xảy ra lỗi không xác định trong quá trình xử lý đề thi.";
        }

        // Strip potential stack traces, connection strings, or access tokens
        var sanitized = Regex.Replace(rawMessage, @"(at\s+[\w\.]+\(.*?\)\s+in\s+.*?:line\s+\d+)", string.Empty, RegexOptions.IgnoreCase);
        sanitized = Regex.Replace(sanitized, @"(password|secret|key|token|bearer)=[\w\-\._~+/]+=*", "***", RegexOptions.IgnoreCase);
        sanitized = sanitized.Trim();

        return string.IsNullOrWhiteSpace(sanitized)
            ? "Đã xảy ra lỗi trong quá trình phân tích đề thi."
            : (sanitized.Length > 500 ? sanitized[..500] : sanitized);
    }
}

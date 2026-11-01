using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Application.Services.Assignments.Models.AiContracts;
using TuteClass.Domain.Entities.Messaging;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Assignments;

public sealed partial class AssignmentService
{
    public Task HandleAssignmentGenerateProgressEventAsync(
        AssignmentGenerateProgressEvent evt,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(evt);
        ValidateAssignmentGenerateBaseEvent(evt.SchemaVersion, evt.MessageId, evt.JobId, evt.RequestedAt);

        if (evt.TotalQuestions < 1 || evt.CompletedQuestions < 0 || evt.CompletedQuestions > evt.TotalQuestions)
        {
            throw new ExamImportEventContractException("AI assignment progress event has invalid question counters.");
        }

        if (string.IsNullOrWhiteSpace(evt.Stage))
        {
            throw new ExamImportEventContractException("AI assignment progress event is missing stage.");
        }

        var progressPercent = (int)Math.Clamp(
            Math.Round(15 + (evt.CompletedQuestions * 80.0 / evt.TotalQuestions)),
            15,
            95);

        return ProcessAssignmentGenerateEventAsync(
            evt.MessageId,
            evt.JobId,
            "ASSIGNMENT_GENERATE_PROGRESSED",
            (job, _) =>
            {
                if (job.Status is ExamImportStatus.Failed or ExamImportStatus.ReviewRequired or
                    ExamImportStatus.Verified or ExamImportStatus.Published)
                {
                    return Task.FromResult(false);
                }

                var nextProgress = Math.Max(job.Progress, progressPercent);
                var nextStage = evt.Stage.Trim();
                if (job.Status is ExamImportStatus.Queued or ExamImportStatus.Uploading)
                {
                    job.MarkAsProcessing(nextProgress, nextStage);
                    return Task.FromResult(true);
                }

                if (nextProgress == job.Progress &&
                    string.Equals(nextStage, job.CurrentStage, StringComparison.Ordinal))
                {
                    return Task.FromResult(false);
                }

                job.TransitionTo(ExamImportStatus.Processing, nextStage, nextProgress);
                return Task.FromResult(true);
            },
            cancellationToken);
    }

    public async Task HandleAssignmentGenerateCompletedEventAsync(
        AssignmentGenerateCompletedEvent evt,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(evt);
        ValidateAssignmentGenerateBaseEvent(evt.SchemaVersion, evt.MessageId, evt.JobId, evt.RequestedAt);

        if (evt.Questions is null)
        {
            throw new ExamImportEventContractException("AI assignment completed event is missing questions.");
        }

        if (stemVisualService is not null)
        {
            var replayJob = await examImportJobRepository.GetByIdAsync(evt.JobId, asNoTracking: true, cancellationToken);
            if (replayJob is not null)
                await stemVisualService.ValidateGenerationReplayAsync(replayJob, evt.Questions, cancellationToken);
        }

        await ProcessAssignmentGenerateEventAsync(
            evt.MessageId,
            evt.JobId,
            "ASSIGNMENT_GENERATE_COMPLETED",
            async (job, ct) =>
            {
                if (job.Source != ExamImportSource.AiGenerate)
                {
                    throw new ExamImportEventContractException(
                        "AI assignment completed event was delivered to a non-AI import job.");
                }

                if (stemVisualService is not null)
                    await stemVisualService.ValidateGenerationReplayAsync(job, evt.Questions, ct);

                if (job.Status is ExamImportStatus.ReviewRequired or ExamImportStatus.Verified or
                    ExamImportStatus.Published or ExamImportStatus.Failed)
                {
                    return false;
                }

                if (job.Status is ExamImportStatus.Queued or ExamImportStatus.Uploading)
                {
                    job.MarkAsProcessing(Math.Max(job.Progress, 95), "savingArtifacts");
                }

                var parsed = stemVisualService is null
                    ? AssignmentGenerationResultMapper.ToExamImportResult(job.ExamName, evt.Questions)
                    : await stemVisualService.PrepareGenerationAsync(job, evt.Questions, ct);
                parsed = AssignmentGenerationResultMapper.ApplyMatrixTags(
                    parsed,
                    evt.Questions,
                    QuestionTagPlan.Deserialize(job.QuestionPlanJson));
                if (parsed.Questions is null || parsed.Questions.Count == 0)
                {
                    job.MarkAsFailed(
                        "EMPTY_AI_ASSIGNMENT",
                        "AI không tạo được câu hỏi hợp lệ để kiểm tra.");
                    return true;
                }

                var bucket = storageOptions.Value.BucketName;
                if (string.IsNullOrWhiteSpace(bucket))
                {
                    throw new InvalidOperationException("Object storage bucket is not configured.");
                }

                var payload = JsonSerializer.Serialize(parsed, ExamImportAiContract.JsonOptions);
                var resultKey = stemVisualService is null
                    ? ExamImportStorageKeyHelper.BuildResultKey(job.JobId)
                    : $"exam-import/{job.JobId}/results/{StemSnapshotProfile.Hash(Encoding.UTF8.GetBytes(payload))}.json";
                await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(payload));
                if (stemVisualService is null)
                    await objectStorageService.UploadAsync(stream, bucket, resultKey, "application/json", ct);
                else
                {
                    await objectStorageService.UploadImmutableAsync(stream, bucket, resultKey, "application/json", ct);
                    await using var stored = await objectStorageService.DownloadAsync(bucket, resultKey, ct)
                        ?? throw new ExamImportEventContractException("Immutable generated result artifact is missing.");
                    var expectedBytes = Encoding.UTF8.GetBytes(payload);
                    var verifiedBytes = new byte[expectedBytes.Length];
                    await stored.ReadExactlyAsync(verifiedBytes, ct);
                    if (!verifiedBytes.AsSpan().SequenceEqual(expectedBytes) || stored.ReadByte() != -1)
                        throw new ExamImportEventContractException("Immutable generated result bytes mismatch.");
                }

                job.MarkAsReviewRequired(
                    previewBucket: null,
                    previewKey: null,
                    resultBucket: bucket,
                    resultKey: resultKey);

                await PersistNormalizedScoreCorrectionsAsync(job, ct);
                return true;
            },
            cancellationToken);
    }

    public Task HandleAssignmentGenerateFailedEventAsync(
        AssignmentGenerateFailedEvent evt,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(evt);
        ValidateAssignmentGenerateBaseEvent(evt.SchemaVersion, evt.MessageId, evt.JobId, evt.RequestedAt);

        if (string.IsNullOrWhiteSpace(evt.ErrorCode) || string.IsNullOrWhiteSpace(evt.ErrorMessage))
        {
            throw new ExamImportEventContractException("AI assignment failed event contains invalid error fields.");
        }

        return ProcessAssignmentGenerateEventAsync(
            evt.MessageId,
            evt.JobId,
            "ASSIGNMENT_GENERATE_FAILED",
            (job, _) =>
            {
                if (job.Status is not (ExamImportStatus.Queued or ExamImportStatus.Uploading or ExamImportStatus.Processing))
                {
                    return Task.FromResult(false);
                }

                job.MarkAsFailed(
                    ExamImportErrorSanitizer.SanitizeCode(evt.ErrorCode),
                    ExamImportErrorSanitizer.SafeAiMessage(evt.ErrorMessage));
                return Task.FromResult(true);
            },
            cancellationToken);
    }

    private async Task ProcessAssignmentGenerateEventAsync(
        Guid eventId,
        Guid jobId,
        string eventType,
        Func<ExamImportJob, CancellationToken, Task<bool>> apply,
        CancellationToken cancellationToken)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        try
        {
            var eventIdText = eventId.ToString();
            if (await processedEventRepository.HasBeenProcessedAsync(eventIdText, cancellationToken))
            {
                await transaction.CommitAsync(cancellationToken);
                logger.LogInformation(
                    "AI assignment-generate event already processed: EventId={EventId}, JobId={JobId}",
                    eventId,
                    jobId);
                return;
            }

            var job = await examImportJobRepository.GetByIdAsync(
                jobId,
                asNoTracking: false,
                cancellationToken);

            if (job is not null)
            {
                if (await apply(job, cancellationToken))
                {
                    examImportJobRepository.Update(job);
                }
            }
            else
            {
                logger.LogWarning(
                    "Received AI assignment-generate event for unknown JobId={JobId}, EventId={EventId}",
                    jobId,
                    eventId);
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
                "AI assignment-generate event committed: EventId={EventId}, JobId={JobId}, EventType={EventType}",
                eventId,
                jobId,
                eventType);
        }
        catch (DuplicateProcessedEventException)
        {
            await SafeRollbackAsync(transaction, eventId, jobId);
            logger.LogInformation(
                "Concurrent duplicate AI assignment-generate event ignored: EventId={EventId}, JobId={JobId}",
                eventId,
                jobId);
        }
        catch
        {
            await SafeRollbackAsync(transaction, eventId, jobId);
            throw;
        }
    }

    private static void ValidateAssignmentGenerateBaseEvent(
        int schemaVersion,
        Guid messageId,
        Guid jobId,
        DateTime requestedAt)
    {
        if (schemaVersion != AssignmentGenerateAiContract.SchemaVersion ||
            messageId == Guid.Empty ||
            jobId == Guid.Empty ||
            requestedAt == default)
        {
            throw new ExamImportEventContractException(
                "AI assignment-generate event is missing required contract fields.");
        }
    }
}

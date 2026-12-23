using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System.Text.Json;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Application.Services.Assignments.Models.AiContracts;
using TuteClass.Application.Services.Assignments.Validators;
using TuteClass.Domain.Entities.Messaging;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Assignments;

public sealed partial class AssignmentService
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
            (job, _) => Task.FromResult(ApplyProgress(job, evt)),
            cancellationToken);
    }

    public async Task HandleCompletedEventAsync(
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

        var taggedJson = await TryBuildTaggedResultJsonAsync(evt, cancellationToken);

        await ProcessEventAtomicallyAsync(
            evt.EventId,
            evt.JobId,
            evt.DocumentId,
            "COMPLETED",
            async (job, ct) =>
            {
                if (!ApplyCompleted(job, evt))
                {
                    return false;
                }

                await SaveTaggedResultOrWarnAsync(job, taggedJson, ct);
                await PersistNormalizedScoreCorrectionsAsync(job, ct);
                return true;
            },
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
            (job, _) => Task.FromResult(ApplyFailed(job, evt)),
            cancellationToken);
    }

    public Task HandleQuestionEditCompletedEventAsync(
        QuestionEditCompletedEvent evt,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(evt);
        ValidateQuestionEditEvent(evt.SchemaVersion, evt.EventId, evt.JobId, evt.EditId, evt.QuestionId, evt.OccurredAt);
        if (!string.Equals(evt.Status, "completed", StringComparison.Ordinal) || evt.ResultJson is null)
        {
            throw new ExamImportEventContractException("AI question-edit completed event is missing result JSON.");
        }

        return ProcessQuestionEditEventAsync(
            evt.EventId,
            evt.JobId,
            evt.EditId,
            "QUESTION_EDIT_COMPLETED",
            edit => ApplyQuestionEditCompleted(edit, evt),
            cancellationToken);
    }

    public Task HandleQuestionEditFailedEventAsync(
        QuestionEditFailedEvent evt,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(evt);
        ValidateQuestionEditEvent(evt.SchemaVersion, evt.EventId, evt.JobId, evt.EditId, evt.QuestionId, evt.OccurredAt);
        if (!string.Equals(evt.Status, "failed", StringComparison.Ordinal) ||
            string.IsNullOrWhiteSpace(evt.ErrorCode) ||
            string.IsNullOrWhiteSpace(evt.ErrorMessage))
        {
            throw new ExamImportEventContractException("AI question-edit failed event contains invalid error fields.");
        }

        return ProcessQuestionEditEventAsync(
            evt.EventId,
            evt.JobId,
            evt.EditId,
            "QUESTION_EDIT_FAILED",
            edit =>
            {
                if (edit.Status is ExamImportQuestionAiEditStatuses.Completed or ExamImportQuestionAiEditStatuses.Failed)
                {
                    return false;
                }

                edit.MarkFailed("AI không thể chỉnh câu hỏi này. Hãy thử lại với mô tả khác.");
                return true;
            },
            cancellationToken);
    }

    private async Task ProcessQuestionEditEventAsync(
        Guid eventId,
        Guid jobId,
        Guid editId,
        string eventType,
        Func<ExamImportQuestionAiEdit, bool> apply,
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
                    "AI question-edit event already processed: EventId={EventId}, EditId={EditId}",
                    eventId,
                    editId);
                return;
            }

            var edit = await examImportJobRepository.GetQuestionAiEditAsync(jobId, editId, cancellationToken)
                ?? throw new InvalidOperationException($"Question AI edit {editId} was not found.");

            if (apply(edit))
            {
                examImportJobRepository.UpdateQuestionAiEdit(edit);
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
                "AI question-edit event committed: EventId={EventId}, JobId={JobId}, EditId={EditId}, EventType={EventType}",
                eventId,
                jobId,
                editId,
                eventType);
        }
        catch (DuplicateProcessedEventException)
        {
            await SafeRollbackAsync(transaction, eventId, jobId);
            logger.LogInformation(
                "Concurrent duplicate AI question-edit event ignored: EventId={EventId}, EditId={EditId}",
                eventId,
                editId);
        }
        catch
        {
            await SafeRollbackAsync(transaction, eventId, jobId);
            throw;
        }
    }

    private static bool ApplyQuestionEditCompleted(ExamImportQuestionAiEdit edit, QuestionEditCompletedEvent evt)
    {
        if (edit.QuestionId != evt.QuestionId)
        {
            throw new ExamImportEventContractException("AI question-edit event question ID does not match.");
        }

        if (edit.Status is ExamImportQuestionAiEditStatuses.Completed or ExamImportQuestionAiEditStatuses.Failed)
        {
            return false;
        }

        var request = JsonSerializer.Deserialize<QuestionEditAiCommand>(
            edit.RequestJson,
            QuestionEditAiContract.JsonOptions);
        var snapshot = request?.Snapshot;
        var score = snapshot?.Score ?? 0m;
        var orderIndex = snapshot is { OrderIndex: > 0 } ? snapshot.OrderIndex : 1;

        try
        {
            var choices = (evt.ResultJson.Choices ?? [])
                .Select((choice, index) => new UpdateExamImportChoiceInput(
                    OptionId: choice.OptionId ?? MatchSnapshotOptionId(snapshot, choice, index),
                    Content: choice.Content,
                    IsCorrect: choice.IsCorrect,
                    OrderIndex: index + 1,
                    Label: choice.Label))
                .ToList();

            var patch = ExamImportQuestionPatchSanitizer.Sanitize(
                evt.ResultJson.Content,
                evt.ResultJson.QuestionType,
                evt.ResultJson.Explanation,
                choices,
                snapshot?.QuestionType ?? "MCQ");

            var stored = new QuestionEditStoredResult(
                Content: patch.Content,
                QuestionType: patch.QuestionType,
                Explanation: patch.Explanation,
                Warning: string.IsNullOrWhiteSpace(evt.ResultJson.Warning) ? null : evt.ResultJson.Warning.Trim(),
                Score: score,
                OrderIndex: orderIndex,
                Choices: patch.Choices,
                NeedsVisual: evt.ResultJson.NeedsVisual,
                FigureSource: string.IsNullOrWhiteSpace(evt.ResultJson.FigureSource) ? null : evt.ResultJson.FigureSource.Trim(),
                FigureAction: QuestionEditFigureActions.Normalize(evt.ResultJson.FigureAction, evt.ResultJson.NeedsVisual),
                FigurePreviewKey: string.IsNullOrWhiteSpace(evt.ResultJson.FigurePreviewKey) ? null : evt.ResultJson.FigurePreviewKey.Trim());
            edit.MarkCompleted(JsonSerializer.Serialize(stored, QuestionEditAiContract.JsonOptions));
            return true;
        }
        catch (BadRequestException ex)
        {
            edit.MarkFailed(ex.Message);
            return true;
        }
    }

    private static Guid? MatchSnapshotOptionId(
        QuestionEditSnapshot? snapshot,
        QuestionEditChoiceSnapshot choice,
        int index)
    {
        if (snapshot?.Choices is null || snapshot.Choices.Count == 0)
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(choice.Label))
        {
            var byLabel = snapshot.Choices.FirstOrDefault(item =>
                string.Equals(item.Label, choice.Label, StringComparison.OrdinalIgnoreCase));
            if (byLabel?.OptionId is Guid labeledId)
            {
                return labeledId;
            }
        }

        return index < snapshot.Choices.Count ? snapshot.Choices[index].OptionId : null;
    }

    private static void ValidateQuestionEditEvent(
        int schemaVersion,
        Guid eventId,
        Guid jobId,
        Guid editId,
        Guid questionId,
        DateTime occurredAt)
    {
        if (schemaVersion != QuestionEditAiContract.SchemaVersion ||
            eventId == Guid.Empty || jobId == Guid.Empty || editId == Guid.Empty ||
            questionId == Guid.Empty || occurredAt == default)
        {
            throw new ExamImportEventContractException("AI question-edit event is missing required v1 contract fields.");
        }
    }

    private async Task ProcessEventAtomicallyAsync(
        Guid eventId,
        Guid jobId,
        Guid documentId,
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

                if (await apply(job, cancellationToken))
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

    private async Task PersistNormalizedScoreCorrectionsAsync(
        ExamImportJob job,
        CancellationToken cancellationToken)
    {
        var existingCorrections = await examImportJobRepository.GetCorrectionsByJobIdAsync(
            job.JobId,
            cancellationToken) ?? [];
        if (existingCorrections.Count > 0)
        {
            return;
        }

        ExamImportParsedResult? parsedResult;
        try
        {
            parsedResult = await ExamImportResultLoader.LoadAndParseResultAsync(
                job,
                objectStorageService,
                storageOptions.Value.BucketName,
                logger,
                cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(
                ex,
                "Could not load AI result to normalize scores for JobId={JobId}. Review can still proceed after batch score update.",
                job.JobId);
            return;
        }

        var questionCount = parsedResult.Questions?.Count ?? 0;
        if (questionCount > ExamImportScoreRules.MaxQuestionCount)
        {
            // ReviewRequired cannot transition to Failed; overwrite status fields directly
            // so the teacher sees a terminal failure instead of invalid review scores.
            job.Status = ExamImportStatus.Failed;
            job.CurrentStage = "failed";
            job.Progress = 100;
            job.ErrorCode = "QUESTION_COUNT_EXCEEDS_SCORE_CAPACITY";
            job.ErrorMessage =
                $"Đề thi có {questionCount} câu, vượt quá giới hạn {ExamImportScoreRules.MaxQuestionCount} câu để giữ tổng điểm 10.00 với bước 0.10.";
            job.CompletedAt ??= DateTime.UtcNow;
            return;
        }

        if (questionCount == 0)
        {
            return;
        }

        var corrections = ExamImportResultLoader.BuildNormalizedScoreCorrections(
            job.JobId,
            createdByUserId: null,
            parsedResult.Questions ?? []);

        foreach (var correction in corrections)
        {
            await examImportJobRepository.AddCorrectionAsync(correction, cancellationToken);
        }

        logger.LogInformation(
            "Normalized exam-import scores persisted: JobId={JobId}, QuestionCount={QuestionCount}",
            job.JobId,
            corrections.Count);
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

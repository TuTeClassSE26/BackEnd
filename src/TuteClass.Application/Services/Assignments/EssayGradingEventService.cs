using System.Text.Json;
using TuteClass.Application.Services.Assignments.Helpers;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Assignments.Models.AiContracts;
using TuteClass.Application.Services.EssayGrading;
using TuteClass.Application.Services.EssayGrading.Models;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Entities.Messaging;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Assignments;

public sealed class EssayGradingEventService(
    IAssignmentRepository assignmentRepository,
    IExamImportJobRepository examImportJobRepository,
    IOutboxRepository outboxRepository,
    IProcessedEventRepository processedEventRepository,
    INotificationRealtimePublisher realtimePublisher,
    IUnitOfWork unitOfWork,
    ILogger<EssayGradingEventService> logger) : IEssayGradingEventService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    public Task HandleProgressEventAsync(
        EssayGradingProgressEvent evt,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(evt);
        logger.LogInformation(
            "AI Essay Grading Progress: JobId={JobId}, AttemptId={AttemptId}, QuestionId={QuestionId}, Stage={Stage}, Percent={Percent}%",
            evt.JobId, evt.AttemptId, evt.QuestionId, evt.Stage, evt.ProgressPercent);
        return Task.CompletedTask;
    }

    public async Task HandleCompletedEventAsync(
        EssayGradingCompletedEvent evt,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(evt);

        var eventIdText = evt.EventId.ToString();
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        try
        {
            if (await processedEventRepository.HasBeenProcessedAsync(eventIdText, cancellationToken))
            {
                await transaction.CommitAsync(cancellationToken);
                logger.LogInformation("AI Essay Grading event already processed: EventId={EventId}, JobId={JobId}", evt.EventId, evt.JobId);
                return;
            }

            var attempt = await assignmentRepository.GetAttemptByIdAsync(
                evt.AttemptId,
                includeDetails: true,
                asNoTracking: false,
                cancellationToken);

            if (attempt is null)
            {
                logger.LogWarning("Received AI grading completed event for unknown AttemptId={AttemptId}", evt.AttemptId);
                await transaction.CommitAsync(cancellationToken);
                return;
            }

            if (!await IsCurrentGradingJobAsync(evt.JobId, evt.AttemptId, cancellationToken))
            {
                await transaction.CommitAsync(cancellationToken);
                return;
            }
            if (attempt.GradesPublishedAt is not null)
            {
                // Grades were published while the AI was grading: the released result must not change under the student.
                logger.LogWarning("Ignoring AI grading result for published attempt {AttemptId}", evt.AttemptId);
                await processedEventRepository.AddAsync(new ProcessedEvent
                {
                    EventId = eventIdText, JobId = evt.JobId, EventType = "ESSAY_GRADING_COMPLETED", ProcessedAt = DateTime.UtcNow
                }, cancellationToken);
                await unitOfWork.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                EssayBatchJobTracker.Record(evt.JobId, evt.AttemptId, [evt.QuestionId]);
                return;
            }
            // Soft-deleted questions are filtered out of Assignment.Questions, so "missing" means the teacher removed
            // the question while the AI was grading. Drop the result (and finish the tracker) instead of retrying forever.
            var gradedQuestion = attempt.Assignment.Questions.FirstOrDefault(q => q.QuestionId == evt.QuestionId);
            if (gradedQuestion is null || gradedQuestion.IsDeleted)
            {
                logger.LogWarning("Ignoring AI grading result for removed question {QuestionId}", evt.QuestionId);
                await processedEventRepository.AddAsync(new ProcessedEvent
                {
                    EventId = eventIdText, JobId = evt.JobId, EventType = "ESSAY_GRADING_COMPLETED", ProcessedAt = DateTime.UtcNow
                }, cancellationToken);
                await unitOfWork.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                EssayBatchJobTracker.Record(evt.JobId, evt.AttemptId, [evt.QuestionId]);
                return;
            }
            if (!IsEssay(gradedQuestion))
            {
                logger.LogWarning("Ignoring AI grading result for non-essay question {QuestionId}", evt.QuestionId);
                await processedEventRepository.AddAsync(new ProcessedEvent
                {
                    EventId = eventIdText, JobId = evt.JobId, EventType = "ESSAY_GRADING_COMPLETED", ProcessedAt = DateTime.UtcNow
                }, cancellationToken);
                await unitOfWork.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                EssayBatchJobTracker.Record(evt.JobId, evt.AttemptId, [evt.QuestionId]);
                return;
            }
            var answer = attempt.StudentAnswers.FirstOrDefault(a => a.QuestionId == evt.QuestionId);
            var now = DateTime.UtcNow;
            var question = attempt.Assignment.Questions.FirstOrDefault(q => q.QuestionId == evt.QuestionId);
            QuestionGradingEvaluationResult? alignment = null;
            IReadOnlyList<StepEvaluationDto>? evaluations = null;
            decimal score;
            string aiFeedbackJson;
            try
            {
                if (!string.IsNullOrWhiteSpace(evt.StepAlignmentDetails))
                {
                    using var doc = JsonDocument.Parse(evt.StepAlignmentDetails);
                    alignment = JsonSerializer.Deserialize<QuestionGradingEvaluationResult>(evt.StepAlignmentDetails, JsonOptions);
                    if (doc.RootElement.TryGetProperty("stepEvaluations", out var steps))
                        evaluations = JsonSerializer.Deserialize<List<StepEvaluationDto>>(steps.GetRawText(), JsonOptions);
                    else if (doc.RootElement.TryGetProperty("step_evaluations", out steps))
                        evaluations = steps.EnumerateArray().Select(e =>
                            e.TryGetProperty("stepIndex", out _)
                                ? JsonSerializer.Deserialize<StepEvaluationDto>(e.GetRawText(), JsonOptions)!
                                : EssayStepMapping.FromBreakdown(JsonSerializer.Deserialize<PythonRubricBreakdownItem>(e.GetRawText(), JsonOptions)!)).ToList();
                }
                if (evaluations == null && !string.IsNullOrWhiteSpace(evt.RubricBreakdown))
                    evaluations = JsonSerializer.Deserialize<List<PythonRubricBreakdownItem>>(evt.RubricBreakdown, JsonOptions)?
                        .Select(EssayStepMapping.FromBreakdown).ToList();
                var stepResults = evaluations?.Select(EssayStepMapping.Map).ToList() ?? [];
                score = EssayStepMapping.Score(question!.Score, evt.Score, evaluations);
                var draftReview = AiDraftRubricReview.Apply(question.Rubric, alignment?.ReviewStatus,
                    alignment?.TeacherReviewReasons, alignment?.IsAutoGeneratedRubric);
                aiFeedbackJson = JsonSerializer.Serialize(new { suggested_score = score,
                    feedback = alignment?.OverallFeedback ?? evt.Feedback,
                    review_status = draftReview.ReviewStatus,
                    teacher_review_reasons = draftReview.Reasons,
                    detected_alternative_method = alignment?.DetectedAlternativeMethod,
                    is_auto_generated_rubric = draftReview.IsAutoGeneratedRubric,
                    warning_message = alignment?.WarningMessage,
                    ai_result = alignment, step_evaluations = stepResults }, JsonOptions);
            }
            catch (Exception ex) when (EssayAiFailure.IsInvalidAiResult(ex))
            {
                // A malformed result would otherwise be retried until it lands in the DLQ with nothing recorded.
                logger.LogWarning(ex, "Invalid AI grading result for question {QuestionId} in attempt {AttemptId}; marking it failed",
                    evt.QuestionId, evt.AttemptId);
                EssayAiFailure.Mark(attempt, evt.QuestionId, EssayAiFailure.InvalidAiResultCode,
                    "Kết quả chấm AI không hợp lệ, hãy chấm lại câu này.", evt.JobId);
                assignmentRepository.UpdateAttempt(attempt);
                await processedEventRepository.AddAsync(new ProcessedEvent
                {
                    EventId = eventIdText, JobId = evt.JobId, EventType = "ESSAY_GRADING_COMPLETED", ProcessedAt = DateTime.UtcNow
                }, cancellationToken);
                await unitOfWork.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                EssayBatchJobTracker.Record(evt.JobId, evt.AttemptId, [], failed: true);
                await TryPublishGradingChangedAsync(new { eventId = evt.EventId, assignmentId = attempt.AssignmentId,
                    batchJobId = EssayBatchJobTracker.ResolveOperationId(evt.JobId), jobId = evt.JobId, attemptId = evt.AttemptId,
                    submissionId = evt.AttemptId, questionId = evt.QuestionId, status = "FAILED",
                    errorCode = EssayAiFailure.InvalidAiResultCode }, evt.AttemptId, cancellationToken);
                return;
            }

            if (answer is null)
            {
                answer = new StudentAnswer
                {
                    AnswerId = Guid.NewGuid(),
                    AttemptId = evt.AttemptId,
                    QuestionId = evt.QuestionId,
                    AnswerText = string.Empty,
                    AiSuggestedScore = score,
                    AiFeedbackJson = aiFeedbackJson,
                    GradingStatus = GradingStatuses.AiSuggested,
                    GradedBy = "AI"
                };
                attempt.StudentAnswers.Add(answer);
            }
            else
            {
                // Do not overwrite AnswerText if it exists
                answer.AiSuggestedScore = score;
                answer.AiFeedbackJson = aiFeedbackJson;
                // A score the teacher typed by hand (not yet confirmed) must not be replaced by the AI suggestion.
                if (EssayAnswerGuards.CanMarkAiSuggested(answer))
                    answer.GradingStatus = GradingStatuses.AiSuggested;
            }

            // Kiểm tra xem tất cả các câu hỏi trong đề thi đã có điểm chưa

            assignmentRepository.UpdateAttempt(attempt);

            await processedEventRepository.AddAsync(new ProcessedEvent
            {
                EventId = eventIdText,
                JobId = evt.JobId,
                EventType = "ESSAY_GRADING_COMPLETED",
                ProcessedAt = DateTime.UtcNow
            }, cancellationToken);

            await unitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            logger.LogInformation(
                "Successfully applied AI Essay Grading result: AttemptId={AttemptId}, QuestionId={QuestionId}, Score={Score}",
                evt.AttemptId, evt.QuestionId, score);

            EssayBatchJobTracker.Record(evt.JobId, evt.AttemptId, [evt.QuestionId]);

            // Notify FE via Realtime SignalR Hub
            try
            {
                await realtimePublisher.PublishEssayGradingChangedAsync(
                    new
                    {
                        eventId = evt.EventId,
                        assignmentId = attempt.AssignmentId,
                        batchJobId = EssayBatchJobTracker.ResolveOperationId(evt.JobId),
                        jobId = evt.JobId,
                        attemptId = evt.AttemptId,
                        questionId = evt.QuestionId,
                        submissionId = evt.AttemptId,
                        status = "COMPLETED"
                    },
                    cancellationToken);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to publish SignalR notification for AttemptId={AttemptId}", evt.AttemptId);
            }
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync(cancellationToken);
            logger.LogError(ex, "Failed to process AI Essay Grading completed event for AttemptId={AttemptId}", evt.AttemptId);
            throw;
        }
    }

    public async Task HandleFailedEventAsync(
        EssayGradingFailedEvent evt,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(evt);
        logger.LogError(
            "AI Essay Grading failed: JobId={JobId}, AttemptId={AttemptId}, QuestionId={QuestionId}, ErrorCode={ErrorCode}, ErrorMessage={ErrorMessage}",
            evt.JobId, evt.AttemptId, evt.QuestionId, evt.ErrorCode, evt.ErrorMessage);

        var eventIdText = evt.EventId.ToString();
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        try
        {
            if (await processedEventRepository.HasBeenProcessedAsync(eventIdText, cancellationToken))
            {
                await transaction.CommitAsync(cancellationToken);
                return;
            }

            if (!await IsCurrentGradingJobAsync(evt.JobId, evt.AttemptId, cancellationToken))
            {
                await transaction.CommitAsync(cancellationToken);
                return;
            }
            var attempt = await assignmentRepository.GetAttemptByIdAsync(evt.AttemptId, true, false, cancellationToken);
            var answer = attempt?.StudentAnswers.FirstOrDefault(a => a.QuestionId == evt.QuestionId);
            // Keeps teacher scores and the previous AI suggestion when a regrade fails.
            if (attempt is not null && answer is not null)
                EssayAiFailure.Mark(attempt, evt.QuestionId, evt.ErrorCode, evt.ErrorMessage, evt.JobId);
            await processedEventRepository.AddAsync(new ProcessedEvent
            {
                EventId = eventIdText,
                JobId = evt.JobId,
                EventType = "ESSAY_GRADING_FAILED",
                ProcessedAt = DateTime.UtcNow
            }, cancellationToken);

            await unitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            EssayBatchJobTracker.Record(evt.JobId, evt.AttemptId, [], failed: true);
            await realtimePublisher.PublishEssayGradingChangedAsync(new { eventId = evt.EventId,
                assignmentId = attempt?.AssignmentId, batchJobId = EssayBatchJobTracker.ResolveOperationId(evt.JobId), jobId = evt.JobId, attemptId = evt.AttemptId,
                submissionId = evt.AttemptId, questionId = evt.QuestionId, status = "FAILED",
                errorCode = evt.ErrorCode, errorMessage = evt.ErrorMessage }, cancellationToken);
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync(cancellationToken);
            logger.LogError(ex, "Failed to mark AI Essay Grading failed event as processed: EventId={EventId}", evt.EventId);
            throw;
        }
    }

    public async Task HandleRubricBatchCompletedEventAsync(
        RubricBatchCompletedEvent evt,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(evt);

        var eventIdText = evt.EventId != Guid.Empty
            ? evt.EventId.ToString()
            : $"RUBRIC_BATCH_{evt.BatchJobId}";
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        try
        {
            if (await processedEventRepository.HasBeenProcessedAsync(eventIdText, cancellationToken))
            {
                await transaction.CommitAsync(cancellationToken);
                logger.LogInformation("Rubric batch completed event already processed: EventId={EventId}, BatchJobId={BatchJobId}", evt.EventId, evt.BatchJobId);
                return;
            }

            var guard = await outboxRepository.GetByAggregateAsync("RubricGenerationSnapshot", evt.BatchJobId.ToString(), cancellationToken);
            var generation = guard is null ? null : JsonSerializer.Deserialize<ScopedRubricGenerationSnapshot>(guard.Payload, JsonOptions);
            var snapshots = generation is not null && generation.JobId == evt.JobId && generation.AssignmentId == evt.AssignmentId
                ? generation.Questions : [];
            if (evt.Rubrics != null && evt.Rubrics.Count > 0)
            {
                if (evt.AssignmentId.HasValue && evt.AssignmentId.Value != Guid.Empty)
                {
                    var assignment = await assignmentRepository.GetAssignmentByIdAsync(
                        evt.AssignmentId.Value,
                        includeQuestions: true,
                        asNoTracking: false,
                        cancellationToken);

                    if (assignment != null && assignment.Questions != null)
                    {
                        foreach (var item in evt.Rubrics)
                        {
                            if (Guid.TryParse(item.QuestionId, out var qid))
                            {
                                var question = assignment.Questions.FirstOrDefault(q => q.QuestionId == qid);
                                var snapshot = snapshots.FirstOrDefault(p => p.QuestionId == qid);
                                if (question != null && !question.IsDeleted && snapshot != null
                                    && question.Content == snapshot.Content && question.Score == snapshot.Score
                                    && question.Rubric == snapshot.Rubric
                                    && question.TeacherReferenceJson == snapshot.TeacherReferenceJson)
                                {
                                    if (!TryBuildRubricDto(item, evt.AssignmentId.Value, qid, question.Score, out var rubricDto))
                                        continue;
                                    if (!string.IsNullOrWhiteSpace(question.Rubric))
                                    {
                                        RubricDto? previous = null;
                                        try { previous = JsonSerializer.Deserialize<RubricDto>(question.Rubric, JsonOptions); }
                                        catch (JsonException) { /* malformed skeleton (e.g. empty rubricId): treat as no previous rubric */ }
                                        // A blank editor skeleton has no real id; keep the freshly generated one.
                                        if (previous is { RubricId: var previousId } && previousId != Guid.Empty)
                                            rubricDto = rubricDto with { RubricId = previousId };
                                    }
                                    question.Rubric = JsonSerializer.Serialize(rubricDto, JsonOptions);
                                }
                            }
                        }
                    }
                }
                
                if (evt.JobId.HasValue && evt.JobId.Value != Guid.Empty)
                {
                    var corrections = await examImportJobRepository.GetCorrectionsByJobIdAsync(
                        evt.JobId.Value, cancellationToken);

                    var job = await examImportJobRepository.GetByIdAsync(evt.JobId.Value, asNoTracking: false, cancellationToken);
                    Assignment? linkedAssignment = null;
                    if (job?.AssignmentId.HasValue == true && job.AssignmentId.Value != Guid.Empty)
                    {
                        linkedAssignment = await assignmentRepository.GetAssignmentByIdAsync(
                            job.AssignmentId.Value,
                            includeQuestions: true,
                            asNoTracking: false,
                            cancellationToken);
                    }

                    foreach (var item in evt.Rubrics)
                    {
                        if (Guid.TryParse(item.QuestionId, out var qid))
                        {
                            var correction = corrections.FirstOrDefault(c => c.QuestionId == qid);
                            var snapshot = snapshots.FirstOrDefault(p => p.QuestionId == qid);
                            if (correction != null && snapshot != null
                                && correction.Content == snapshot.Content && correction.Score == snapshot.Score
                                && correction.Rubric == snapshot.Rubric
                                && linkedAssignment?.Questions.FirstOrDefault(q => q.QuestionId == qid && !q.IsDeleted)?.TeacherReferenceJson == snapshot.TeacherReferenceJson
                                && (!snapshot.ReferenceAssignmentId.HasValue
                                    || (linkedAssignment?.AssignmentId == snapshot.ReferenceAssignmentId
                                        && linkedAssignment.Questions.Any(q => q.QuestionId == qid && !q.IsDeleted
                                            && q.TeacherReferenceJson == snapshot.TeacherReferenceJson))))
                            {
                                if (!TryBuildRubricDto(item, linkedAssignment?.AssignmentId ?? evt.AssignmentId, qid, correction.Score, out var rubricDto))
                                    continue;
                                var serializedRubric = JsonSerializer.Serialize(rubricDto, JsonOptions);
                                correction.Rubric = serializedRubric;
                                examImportJobRepository.UpdateCorrection(correction);

                                if (linkedAssignment?.Questions != null)
                                {
                                    var draftQuestion = linkedAssignment.Questions.FirstOrDefault(q => q.QuestionId == qid);
                                    if (draftQuestion != null && string.IsNullOrWhiteSpace(draftQuestion.Rubric))
                                    {
                                        draftQuestion.Rubric = serializedRubric;
                                    }
                                }
                            }
                        }
                    }
                }
            }

            await processedEventRepository.AddAsync(new ProcessedEvent
            {
                EventId = eventIdText,
                EventType = "RUBRIC_BATCH_COMPLETED",
                ProcessedAt = DateTime.UtcNow
            }, cancellationToken);

            await unitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            logger.LogInformation(
                "Rubric Batch Completed & Persisted: BatchJobId={BatchJobId}, Total={TotalCount}, Success={SuccessCount}",
                evt.BatchJobId, evt.TotalCount, evt.SuccessCount);
            foreach (var failed in evt.FailedQuestions ?? [])
                logger.LogWarning("Rubric generation failed in batch {BatchJobId} for question {QuestionId}: {ErrorCode} {ErrorMessage}",
                    evt.BatchJobId, failed.QuestionId, failed.ErrorCode, failed.ErrorMessage);

            await realtimePublisher.PublishRubricBatchCompletedAsync(evt, cancellationToken);
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync(cancellationToken);
            logger.LogError(ex, "Failed to handle Rubric Batch Completed event: EventId={EventId}, BatchJobId={BatchJobId}", evt.EventId, evt.BatchJobId);
            throw;
        }
    }

    #region Private Helpers

    /// <summary>
    /// A generated item without any step (or one that cannot be mapped) must not replace the question's rubric:
    /// that would wipe a teacher-written or earlier rubric with an empty one. The question keeps what it had.
    /// </summary>
    private bool TryBuildRubricDto(RubricBatchCompletedEventItem item, Guid? assignmentId, Guid questionId,
        decimal questionScore, out RubricDto rubric)
    {
        try
        {
            rubric = BuildRubricDto(item, assignmentId, questionId, questionScore);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Skipping unusable generated rubric for question {QuestionId}", questionId);
            rubric = null!;
            return false;
        }
        if (rubric.Steps.Count > 0) return true;
        logger.LogWarning("Skipping generated rubric without steps for question {QuestionId}", questionId);
        return false;
    }

    private static RubricDto BuildRubricDto(
        RubricBatchCompletedEventItem item,
        Guid? assignmentId,
        Guid questionId,
        decimal questionScore)
    {
        var rubricId = Guid.TryParse(item.RubricId, out var rid) && rid != Guid.Empty
            ? rid
            : Guid.NewGuid();

        var maxScore = questionScore > 0 ? questionScore : 10.0m;
        var mappedMethods = new List<RubricMethodDto>();

        var rawMethods = item.Methods is { Count: > 0 }
            ? item.Methods
            : (item.SolutionMethod != null ? [item.SolutionMethod] : Array.Empty<SolutionMethodAiDto>());

        foreach (var m in rawMethods)
        {
            if (m.Checkpoints != null && m.Checkpoints.Count > 0)
            {
                var methodSteps = RubricCheckpointMapper.ToSteps(m.Checkpoints, maxScore);
                mappedMethods.Add(new RubricMethodDto(
                    MethodId: m.MethodId ?? $"M{mappedMethods.Count + 1:D2}",
                    MethodName: m.MethodName ?? (m.IsPrimary ? "Cách 1: Phương pháp chuẩn" : $"Cách {mappedMethods.Count + 1}"),
                    IsPrimary: m.IsPrimary,
                    Steps: methodSteps));
            }
        }

        var primaryMethod = mappedMethods.FirstOrDefault(m => m.IsPrimary) ?? mappedMethods.FirstOrDefault();
        var steps = primaryMethod?.Steps ?? [];
        var totalScore = steps.Count > 0 ? steps.Sum(s => s.MaxScore) : maxScore;

        return new RubricDto(
            RubricId: rubricId,
            AssignmentId: assignmentId ?? Guid.Empty,
            QuestionId: questionId,
            IsOfficial: false,
            SessionInfo: null,
            Steps: steps,
            TotalScore: totalScore,
            UpdatedAt: DateTime.UtcNow,
            CoreConcept: item.CoreConcept,
            FinalAnswer: item.FinalAnswer,
            StrategySteps: item.StrategySteps,
            CommonPitfalls: CommonPitfallRules.Clean(item.CommonPitfalls),
            Methods: mappedMethods.Count > 0 ? mappedMethods : null,
            FinalAnswerSource: AiDraftRubricReview.AiSource,
            ReviewWarnings: CommonPitfallRules.CleanReviewWarnings(item.ReviewWarnings));
    }

    public async Task HandleSubmissionGradingCompletedEventAsync(
        SubmissionGradingCompletedEvent evt,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(evt);

        var eventIdText = evt.EventId.ToString();
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        try
        {
            if (await processedEventRepository.HasBeenProcessedAsync(eventIdText, cancellationToken))
            {
                await transaction.CommitAsync(cancellationToken);
                logger.LogInformation("AI Submission Grading completed event already processed: EventId={EventId}, JobId={JobId}", evt.EventId, evt.JobId);
                return;
            }

            var attempt = await assignmentRepository.GetAttemptByIdAsync(
                evt.SubmissionId,
                includeDetails: true,
                asNoTracking: false,
                cancellationToken);

            if (attempt is null)
            {
                logger.LogWarning("Received AI submission grading completed event for unknown SubmissionId/AttemptId={SubmissionId}", evt.SubmissionId);
                await transaction.CommitAsync(cancellationToken);
                return;
            }

            var now = DateTime.UtcNow;

            if (!await IsCurrentGradingJobAsync(evt.JobId, evt.SubmissionId, cancellationToken))
            {
                // A newer grading of this submission replaced this job: record it so the old batch still finishes.
                await processedEventRepository.AddAsync(new ProcessedEvent
                {
                    EventId = eventIdText, JobId = evt.JobId, EventType = EssayBatchJobSnapshot.SupersededEventType, ProcessedAt = now
                }, cancellationToken);
                await unitOfWork.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return;
            }
            if (attempt.GradesPublishedAt is not null)
            {
                // Grades were published while the AI was grading: the released result must not change under the student.
                logger.LogWarning("Ignoring AI grading result for published attempt {AttemptId}", evt.SubmissionId);
                await processedEventRepository.AddAsync(new ProcessedEvent
                {
                    EventId = eventIdText, JobId = evt.JobId, EventType = EssayBatchJobSnapshot.SupersededEventType, ProcessedAt = now
                }, cancellationToken);
                await unitOfWork.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                EssayBatchJobTracker.Record(evt.JobId, evt.SubmissionId, evt.GradedQuestions?.Select(q => q.QuestionId) ?? []);
                return;
            }
            // Bulk Save scored items for this submission. One bad question result must not lose the others:
            // a malformed item is recorded as that question's failure and the rest are still saved.
            var failedQuestionIds = new List<Guid>();
            if (evt.GradedQuestions != null && evt.GradedQuestions.Count > 0)
            {
                foreach (var item in evt.GradedQuestions)
                {
                    var answer = attempt.StudentAnswers.FirstOrDefault(a => a.QuestionId == item.QuestionId);
                    var question = attempt.Assignment.Questions.FirstOrDefault(q => q.QuestionId == item.QuestionId);

                    if (question is null || question.IsDeleted)
                    {
                        // Removed while the AI was grading (soft-deleted rows are filtered out): skip it, keep the rest.
                        logger.LogWarning("Ignoring AI grading result for removed question {QuestionId}", item.QuestionId);
                        continue;
                    }
                    if (!IsEssay(question))
                    {
                        logger.LogWarning("Ignoring AI grading result for non-essay question {QuestionId} in attempt {AttemptId}",
                            item.QuestionId, evt.SubmissionId);
                        continue;
                    }

                    string aiFeedbackJson;
                    decimal score;
                    try
                    {
                        var alignment = !string.IsNullOrWhiteSpace(item.StepAlignmentDetails)
                            ? JsonSerializer.Deserialize<QuestionGradingEvaluationResult>(item.StepAlignmentDetails, JsonOptions)
                            : null;
                        IReadOnlyList<StepEvaluationDto>? evaluations = item.StepEvaluations;
                        if (evaluations == null && !string.IsNullOrWhiteSpace(item.StepAlignmentDetails))
                        {
                            using var doc = JsonDocument.Parse(item.StepAlignmentDetails);
                            if (doc.RootElement.TryGetProperty("stepEvaluations", out var steps)
                                || doc.RootElement.TryGetProperty("step_evaluations", out steps))
                                evaluations = JsonSerializer.Deserialize<List<StepEvaluationDto>>(steps.GetRawText(), JsonOptions);
                        }
                        if (evaluations == null && !string.IsNullOrWhiteSpace(item.RubricBreakdown))
                            evaluations = JsonSerializer.Deserialize<List<PythonRubricBreakdownItem>>(item.RubricBreakdown, JsonOptions)?
                                .Select(EssayStepMapping.FromBreakdown).ToList();
                        var stepResults = evaluations?.Select(EssayStepMapping.Map).ToList() ?? [];
                        score = EssayStepMapping.Score(question.Score, item.EffectiveScore, evaluations);

                        var draftReview = AiDraftRubricReview.Apply(question.Rubric,
                            item.ReviewStatus ?? alignment?.ReviewStatus,
                            item.TeacherReviewReasons ?? alignment?.TeacherReviewReasons,
                            alignment?.IsAutoGeneratedRubric);
                        var aiFeedbackObj = new
                        {
                            suggested_score = score,
                            review_status = draftReview.ReviewStatus,
                            teacher_review_reasons = draftReview.Reasons,
                            feedback = alignment?.OverallFeedback ?? item.Feedback,
                            detected_alternative_method = alignment?.DetectedAlternativeMethod,
                            is_auto_generated_rubric = draftReview.IsAutoGeneratedRubric,
                            warning_message = alignment?.WarningMessage,
                            ai_result = alignment,
                            step_evaluations = stepResults
                        };

                        aiFeedbackJson = JsonSerializer.Serialize(aiFeedbackObj, JsonOptions);
                    }
                    catch (Exception ex) when (EssayAiFailure.IsInvalidAiResult(ex))
                    {
                        logger.LogWarning(ex, "Invalid AI grading result for question {QuestionId} in attempt {AttemptId}; marking it failed",
                            item.QuestionId, evt.SubmissionId);
                        EssayAiFailure.Mark(attempt, item.QuestionId, EssayAiFailure.InvalidAiResultCode,
                            "Kết quả chấm AI không hợp lệ, hãy chấm lại câu này.", evt.JobId);
                        failedQuestionIds.Add(item.QuestionId);
                        continue;
                    }

                    if (answer is null)
                    {
                        answer = new StudentAnswer
                        {
                            AnswerId = Guid.NewGuid(),
                            AttemptId = evt.SubmissionId,
                            QuestionId = item.QuestionId,
                            AnswerText = string.Empty,
                            AiSuggestedScore = score,
                            AiFeedbackJson = aiFeedbackJson,
                            GradingStatus = GradingStatuses.AiSuggested,
                            GradedBy = "AI"
                        };
                        attempt.StudentAnswers.Add(answer);
                    }
                    else
                    {
                        answer.AiSuggestedScore = score;
                        answer.AiFeedbackJson = aiFeedbackJson;
                        // A score the teacher typed by hand (not yet confirmed) must not be replaced by the AI suggestion.
                        if (EssayAnswerGuards.CanMarkAiSuggested(answer))
                            answer.GradingStatus = GradingStatuses.AiSuggested;
                    }
                }
            }

            // Questions the AI itself could not grade while the rest of the submission succeeded.
            foreach (var failed in evt.FailedQuestions ?? [])
            {
                var question = attempt.Assignment.Questions.FirstOrDefault(q => q.QuestionId == failed.QuestionId);
                if (question is null || question.IsDeleted || !IsEssay(question)) continue;
                EssayAiFailure.Mark(attempt, failed.QuestionId, failed.ErrorCode, failed.ErrorMessage, evt.JobId);
                failedQuestionIds.Add(failed.QuestionId);
            }

            assignmentRepository.UpdateAttempt(attempt);

            await processedEventRepository.AddAsync(new ProcessedEvent
            {
                EventId = eventIdText,
                JobId = evt.JobId,
                EventType = failedQuestionIds.Count > 0 ? EssayBatchJobSnapshot.PartialEventType : EssayBatchJobSnapshot.CompletedEventType,
                ProcessedAt = now
            }, cancellationToken);

            await unitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            logger.LogInformation("Successfully processed submission grading completed: SubmissionId={SubmissionId}", evt.SubmissionId);

            EssayBatchJobTracker.Record(evt.JobId, evt.SubmissionId,
                (evt.GradedQuestions?.Select(q => q.QuestionId) ?? []).Except(failedQuestionIds),
                failed: failedQuestionIds.Count > 0);

            // Notify FE via Realtime SignalR Hub
            try
            {
                var assignmentId = attempt.AssignmentId;
                await realtimePublisher.PublishEssayGradingChangedAsync(
                    new
                    {
                        eventId = evt.EventId,
                        assignmentId = assignmentId,
                        batchJobId = EssayBatchJobTracker.ResolveOperationId(evt.JobId),
                        jobId = evt.JobId,
                        submissionId = evt.SubmissionId,
                        // FAILED with a submission scope is shown as a per-submission warning, not a whole-job failure.
                        status = failedQuestionIds.Count > 0 ? "FAILED" : "COMPLETED",
                        errorMessage = failedQuestionIds.Count > 0
                            ? $"AI chưa chấm được {failedQuestionIds.Count} câu của bài này. Các câu còn lại đã có gợi ý; hãy chấm lại các câu lỗi."
                            : null,
                        failedQuestionIds
                    },
                    cancellationToken);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to publish SignalR notification for SubmissionId={SubmissionId}", evt.SubmissionId);
            }
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync(cancellationToken);
            logger.LogError(ex, "Failed to process SUBMISSION_GRADING_COMPLETED event for SubmissionId={SubmissionId}", evt.SubmissionId);
            throw;
        }
    }

    public Task HandleRubricBatchFailedEventAsync(
        RubricBatchFailedEvent evt,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(evt);
        logger.LogError(
            "AI Rubric Batch Generation Failed: BatchJobId={BatchJobId}, JobId={JobId}, AssignmentId={AssignmentId}, ErrorCode={ErrorCode}, ErrorMessage={ErrorMessage}",
            evt.BatchJobId, evt.JobId, evt.AssignmentId, evt.ErrorCode, evt.ErrorMessage);

        return realtimePublisher.PublishRubricBatchCompletedAsync(new {
            batchJobId = evt.BatchJobId, jobId = evt.JobId,
            assignmentId = evt.AssignmentId, status = "FAILED", errorCode = evt.ErrorCode, errorMessage = evt.ErrorMessage
        }, cancellationToken);
    }

    public async Task HandleSubmissionGradingFailedEventAsync(SubmissionGradingFailedEvent evt, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(evt);
        if (!evt.SubmissionId.HasValue) return;
        Guid? assignmentId = null;
        var eventId = evt.EventId?.ToString();
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        try
        {
            if (eventId is not null && await processedEventRepository.HasBeenProcessedAsync(eventId, cancellationToken))
            {
                await transaction.CommitAsync(cancellationToken);
                return;
            }
            if (evt.JobId.HasValue && !await IsCurrentGradingJobAsync(evt.JobId.Value, evt.SubmissionId.Value, cancellationToken))
            {
                if (eventId is not null)
                {
                    await processedEventRepository.AddAsync(new ProcessedEvent
                    {
                        EventId = eventId, JobId = evt.JobId.Value, EventType = EssayBatchJobSnapshot.SupersededEventType,
                        ProcessedAt = DateTime.UtcNow
                    }, cancellationToken);
                    await unitOfWork.SaveChangesAsync(cancellationToken);
                }
                await transaction.CommitAsync(cancellationToken);
                return;
            }
            var attempt = await assignmentRepository.GetAttemptByIdAsync(evt.SubmissionId.Value, true, false, cancellationToken);
            if (attempt is not null)
            {
                assignmentId = attempt.AssignmentId;
                // Only the questions this job was asked to grade; skipped ones (no rubric, unreadable) keep their state.
                var jobQuestionIds = evt.JobId.HasValue
                    ? await GetGradingJobQuestionIdsAsync(evt.JobId.Value, evt.SubmissionId.Value, cancellationToken)
                    : null;
                foreach (var question in attempt.Assignment.Questions.Where(q => !q.IsDeleted && IsEssay(q)))
                {
                    if (jobQuestionIds is not null && !jobQuestionIds.Contains(question.QuestionId)) continue;
                    // Keeps teacher scores and the previous AI suggestion when a regrade fails.
                    EssayAiFailure.Mark(attempt, question.QuestionId, evt.ErrorCode, evt.ErrorMessage, evt.JobId);
                }

                assignmentRepository.UpdateAttempt(attempt);
            }
            if (eventId is not null) await processedEventRepository.AddAsync(new ProcessedEvent {
                EventId = eventId, JobId = evt.JobId ?? Guid.Empty, EventType = EssayBatchJobSnapshot.FailedEventType,
                ProcessedAt = DateTime.UtcNow
            }, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
        if (evt.JobId.HasValue) EssayBatchJobTracker.Record(evt.JobId.Value, evt.SubmissionId.Value, [], failed: true);
        try
        {
            await realtimePublisher.PublishEssayGradingChangedAsync(new {
                eventId = evt.EventId, assignmentId, batchJobId = evt.JobId.HasValue ? EssayBatchJobTracker.ResolveOperationId(evt.JobId.Value) : (Guid?)null, jobId = evt.JobId, submissionId = evt.SubmissionId,
                status = "FAILED", errorCode = evt.ErrorCode, errorMessage = evt.ErrorMessage
            }, cancellationToken);
        }
        catch (Exception ex) { logger.LogWarning(ex, "Failed to broadcast submission failure {SubmissionId}", evt.SubmissionId); }
    }

    private static bool IsEssay(AssignmentQuestion question) =>
        string.Equals(question.QuestionType, "ESSAY", StringComparison.OrdinalIgnoreCase);

    private async Task TryPublishGradingChangedAsync(object payload, Guid attemptId, CancellationToken cancellationToken)
    {
        try
        {
            await realtimePublisher.PublishEssayGradingChangedAsync(payload, cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to publish SignalR notification for AttemptId={AttemptId}", attemptId);
        }
    }

    /// <summary>The question ids the given submission grading job asked the AI to grade; null when unknown (legacy job).</summary>
    private async Task<HashSet<Guid>?> GetGradingJobQuestionIdsAsync(Guid jobId, Guid attemptId, CancellationToken cancellationToken)
    {
        var latest = await outboxRepository.GetByAggregateAsync("EssayGradingRequested", attemptId.ToString(), cancellationToken);
        if (latest is null) return null;
        try
        {
            using var document = JsonDocument.Parse(latest.Payload);
            var root = document.RootElement;
            if (!root.TryGetProperty("job_id", out var job) || !job.TryGetGuid(out var latestJobId) || latestJobId != jobId)
                return null;
            if (!root.TryGetProperty("questions", out var questions) || questions.ValueKind != JsonValueKind.Array)
                return root.TryGetProperty("question_id", out var single) && single.ValueKind == JsonValueKind.String
                       && Guid.TryParse(single.GetString(), out var singleId)
                    ? [singleId]
                    : null;
            var ids = new HashSet<Guid>();
            foreach (var question in questions.EnumerateArray())
                if (question.ValueKind == JsonValueKind.Object && question.TryGetProperty("question_id", out var id)
                    && id.ValueKind == JsonValueKind.String && Guid.TryParse(id.GetString(), out var parsed))
                    ids.Add(parsed);
            return ids;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private async Task<bool> IsCurrentGradingJobAsync(Guid jobId, Guid attemptId, CancellationToken cancellationToken)
    {
        var latest = await outboxRepository.GetByAggregateAsync("EssayGradingRequested", attemptId.ToString(), cancellationToken);
        if (latest is null) return true; // Compatibility with legacy events without a submission command.
        using var document = JsonDocument.Parse(latest.Payload);
        return document.RootElement.TryGetProperty("job_id", out var value)
            && value.TryGetGuid(out var latestJobId) && latestJobId == jobId;
    }

    #endregion
}

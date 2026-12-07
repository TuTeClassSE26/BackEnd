using System.Text.Json;
using TuteClass.Application.Services.Assignments.Helpers;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Assignments.Models.AiContracts;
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
            // Soft-deleted questions are filtered out of Assignment.Questions, so "missing" means the teacher removed
            // the question while the AI was grading. Drop the result (and finish the tracker) instead of retrying forever.
            var gradedQuestion = attempt.Assignment.Questions.FirstOrDefault(q => q.QuestionId == evt.QuestionId);
            if (gradedQuestion is null || gradedQuestion.IsDeleted)
            {
                logger.LogWarning("Ignoring AI grading result for removed question {QuestionId}", evt.QuestionId);
                await processedEventRepository.AddAsync(new ProcessedEvent
                {
                    EventId = eventIdText, EventType = "ESSAY_GRADING_COMPLETED", ProcessedAt = DateTime.UtcNow
                }, cancellationToken);
                await unitOfWork.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                EssayBatchJobTracker.Record(evt.JobId, evt.AttemptId, [evt.QuestionId]);
                return;
            }
            if (gradedQuestion.QuestionType != "ESSAY")
                throw new BadRequestException("AI result question does not belong to this essay attempt.");
            var answer = attempt.StudentAnswers.FirstOrDefault(a => a.QuestionId == evt.QuestionId);
            var now = DateTime.UtcNow;
            var question = attempt.Assignment.Questions.FirstOrDefault(q => q.QuestionId == evt.QuestionId);
            QuestionGradingEvaluationResult? alignment = null;
            IReadOnlyList<StepEvaluationDto>? evaluations = null;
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
            var score = EssayStepMapping.Score(question!.Score, evt.Score, evaluations);
            var draftReview = AiDraftRubricReview.Apply(question.Rubric, alignment?.ReviewStatus,
                alignment?.TeacherReviewReasons, alignment?.IsAutoGeneratedRubric);
            var aiFeedbackJson = JsonSerializer.Serialize(new { suggested_score = score,
                feedback = alignment?.OverallFeedback ?? evt.Feedback,
                review_status = draftReview.ReviewStatus,
                teacher_review_reasons = draftReview.Reasons,
                detected_alternative_method = alignment?.DetectedAlternativeMethod,
                is_auto_generated_rubric = draftReview.IsAutoGeneratedRubric,
                warning_message = alignment?.WarningMessage,
                ai_result = alignment, step_evaluations = stepResults }, JsonOptions);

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
            if (answer is not null && answer.GradingStatus != GradingStatuses.TeacherConfirmed)
            {
                answer.GradingStatus = GradingStatuses.AiFailed;
                answer.AiFeedbackJson = JsonSerializer.Serialize(new { status = "FAILED", errorCode = evt.ErrorCode, errorMessage = evt.ErrorMessage, jobId = evt.JobId }, JsonOptions);
            }
            await processedEventRepository.AddAsync(new ProcessedEvent
            {
                EventId = eventIdText,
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
                                    var rubricDto = BuildRubricDto(item, evt.AssignmentId.Value, qid, question.Score);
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
                                var rubricDto = BuildRubricDto(item, linkedAssignment?.AssignmentId ?? evt.AssignmentId, qid, correction.Score);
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

        if (item.Methods != null && item.Methods.Count > 0)
        {
            foreach (var m in item.Methods)
            {
                if (m.Checkpoints != null && m.Checkpoints.Count > 0)
                {
                    var methodSteps = MapCheckpointsToSteps(m.Checkpoints, maxScore);
                    mappedMethods.Add(new RubricMethodDto(
                        MethodId: m.MethodId ?? $"M{mappedMethods.Count + 1:D2}",
                        MethodName: m.MethodName ?? (m.IsPrimary ? "Cách 1: Phương pháp chuẩn" : $"Cách {mappedMethods.Count + 1}"),
                        IsPrimary: m.IsPrimary,
                        Steps: methodSteps));
                }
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
            CommonPitfalls: item.CommonPitfalls,
            Methods: mappedMethods.Count > 0 ? mappedMethods : null,
            FinalAnswerSource: AiDraftRubricReview.AiSource);
    }

    private static List<RubricStepDto> MapCheckpointsToSteps(
        IReadOnlyList<SemanticCheckpointAiDto> checkpoints,
        decimal maxScore)
    {
        var generatedSteps = new List<RubricStepDto>();
        if (checkpoints == null || checkpoints.Count == 0) return generatedSteps;

        bool aiCalculatedScores = checkpoints.All(c => c.MaxScore.HasValue && c.MaxScore.Value > 0);

        if (aiCalculatedScores)
        {
            for (int i = 0; i < checkpoints.Count; i++)
            {
                var c = checkpoints[i];
                var stepName = !string.IsNullOrWhiteSpace(c.Name) ? c.Name : (!string.IsNullOrWhiteSpace(c.Description) ? c.Description : $"Bước {c.StepOrder}");
                var solution = !string.IsNullOrWhiteSpace(c.ExpectedOutcome) ? c.ExpectedOutcome : c.SolutionKey;

                generatedSteps.Add(new RubricStepDto(
                    StepNumber: c.StepOrder > 0 ? c.StepOrder : i + 1,
                    Description: stepName,
                    MaxScore: c.MaxScore!.Value,
                    SolutionKey: solution,
                    Criteria: c.Criteria ?? stepName));
            }

            return generatedSteps;
        }

        var rawTotal = checkpoints.Sum(c => (c.RelativeWeight.HasValue && c.RelativeWeight.Value > 0) ? c.RelativeWeight.Value
            : ((c.MaxScore.HasValue && c.MaxScore.Value > 0) ? c.MaxScore.Value : 1.0m));
        var ratio = maxScore / (rawTotal > 0 ? rawTotal : checkpoints.Count);
        decimal accumulatedScore = 0.0m;

        for (int i = 0; i < checkpoints.Count; i++)
        {
            var c = checkpoints[i];
            var stepName = !string.IsNullOrWhiteSpace(c.Name) ? c.Name : (!string.IsNullOrWhiteSpace(c.Description) ? c.Description : $"Bước {c.StepOrder}");
            var solution = !string.IsNullOrWhiteSpace(c.ExpectedOutcome) ? c.ExpectedOutcome : c.SolutionKey;

            decimal stepScore;
            if (i == checkpoints.Count - 1)
            {
                stepScore = Math.Round(maxScore - accumulatedScore, 2);
            }
            else
            {
                var raw = (c.RelativeWeight.HasValue && c.RelativeWeight.Value > 0) ? c.RelativeWeight.Value
                    : ((c.MaxScore.HasValue && c.MaxScore.Value > 0) ? c.MaxScore.Value : 1.0m);
                stepScore = Math.Round(raw * ratio, 2);
                accumulatedScore += stepScore;
            }

            generatedSteps.Add(new RubricStepDto(
                StepNumber: c.StepOrder > 0 ? c.StepOrder : i + 1,
                Description: stepName,
                MaxScore: stepScore,
                SolutionKey: solution,
                Criteria: c.Criteria ?? stepName));
        }

        return generatedSteps;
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
                await transaction.CommitAsync(cancellationToken);
                return;
            }
            // Bulk Save scored items for this submission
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
                    if (question.QuestionType != "ESSAY")
                        throw new BadRequestException("AI question does not belong to this essay submission.");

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
                    var score = EssayStepMapping.Score(question.Score, item.EffectiveScore, evaluations);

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

                    var aiFeedbackJson = JsonSerializer.Serialize(aiFeedbackObj, JsonOptions);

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

            // Check if all questions in the assignment have been graded

            assignmentRepository.UpdateAttempt(attempt);

            await processedEventRepository.AddAsync(new ProcessedEvent
            {
                EventId = eventIdText,
                EventType = "SUBMISSION_GRADING_COMPLETED",
                ProcessedAt = now
            }, cancellationToken);

            await unitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            logger.LogInformation("Successfully processed submission grading completed: SubmissionId={SubmissionId}", evt.SubmissionId);

            EssayBatchJobTracker.Record(evt.JobId, evt.SubmissionId, evt.GradedQuestions?.Select(q => q.QuestionId) ?? []);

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
                        status = "COMPLETED"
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
                await transaction.CommitAsync(cancellationToken);
                return;
            }
            var attempt = await assignmentRepository.GetAttemptByIdAsync(evt.SubmissionId.Value, true, false, cancellationToken);
            if (attempt is not null)
            {
                assignmentId = attempt.AssignmentId;
                foreach (var question in attempt.Assignment.Questions.Where(q => !q.IsDeleted && q.QuestionType == "ESSAY"))
                {
                    var answer = attempt.StudentAnswers.FirstOrDefault(a => a.QuestionId == question.QuestionId);
                    if (answer is null)
                    {
                        answer = new StudentAnswer { AttemptId = attempt.AttemptId, QuestionId = question.QuestionId,
                            GradingStatus = GradingStatuses.AiFailed };
                        attempt.StudentAnswers.Add(answer);
                    }
                    if (answer.GradingStatus == GradingStatuses.TeacherConfirmed) continue;
                    answer.GradingStatus = GradingStatuses.AiFailed;
                    answer.AiFeedbackJson = JsonSerializer.Serialize(new { status = "FAILED", errorCode = evt.ErrorCode,
                        errorMessage = evt.ErrorMessage, jobId = evt.JobId }, JsonOptions);
                }

                assignmentRepository.UpdateAttempt(attempt);
            }
            if (eventId is not null) await processedEventRepository.AddAsync(new ProcessedEvent {
                EventId = eventId, EventType = "SUBMISSION_GRADING_FAILED", ProcessedAt = DateTime.UtcNow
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

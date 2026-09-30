using System.Text.Json;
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

            var answer = attempt.StudentAnswers.FirstOrDefault(a => a.QuestionId == evt.QuestionId);
            var now = DateTime.UtcNow;
            var question = attempt.Assignment.Questions.FirstOrDefault(q => q.QuestionId == evt.QuestionId);
            RubricDto? rubric = null;
            if (!string.IsNullOrWhiteSpace(question?.Rubric))
            {
                try { rubric = JsonSerializer.Deserialize<RubricDto>(question.Rubric, JsonOptions); } catch { }
            }

            var stepResults = new List<StepEvaluationResultDto>();
            JsonElement? stepsArray = null;

            if (!string.IsNullOrWhiteSpace(evt.StepAlignmentDetails))
            {
                try
                {
                    using var doc = JsonDocument.Parse(evt.StepAlignmentDetails);
                    if (doc.RootElement.TryGetProperty("step_evaluations", out var stepsEl) && stepsEl.ValueKind == JsonValueKind.Array)
                    {
                        stepsArray = stepsEl.Clone();
                    }
                }
                catch (JsonException ex) { logger.LogWarning(ex, "Failed to parse StepAlignmentDetails for QuestionId={QuestionId}", evt.QuestionId); }
            }

            if (stepsArray == null && !string.IsNullOrWhiteSpace(evt.RubricBreakdown))
            {
                try
                {
                    using var doc = JsonDocument.Parse(evt.RubricBreakdown);
                    if (doc.RootElement.ValueKind == JsonValueKind.Array)
                    {
                        stepsArray = doc.RootElement.Clone();
                    }
                }
                catch (JsonException ex) { logger.LogWarning(ex, "Failed to parse RubricBreakdown for QuestionId={QuestionId}", evt.QuestionId); }
            }

            if (stepsArray.HasValue)
            {
                foreach (var element in stepsArray.Value.EnumerateArray())
                {
                    int stepIndex = element.TryGetProperty("step_index", out var sIdx) ? sIdx.GetInt32() : 0;
                    string status = element.TryGetProperty("status", out var st) ? st.GetString() ?? "passed" : "passed";
                    decimal deduction = element.TryGetProperty("deduction", out var ded) ? ded.GetDecimal() : 0m;
                    string feedback = element.TryGetProperty("feedback", out var fb) ? fb.GetString() ?? string.Empty : string.Empty;
                    bool consequentialError = element.TryGetProperty("consequential_error", out var ce) && ce.GetBoolean();
                    bool isFirstMeaningfulError = element.TryGetProperty("is_first_meaningful_error", out var fme) && fme.GetBoolean();

                    var matchedStep = rubric?.Steps?.FirstOrDefault(s => s.StepNumber == stepIndex);
                    var stepMaxScore = matchedStep?.MaxScore ?? deduction;

                    stepResults.Add(new StepEvaluationResultDto(
                        StepNumber: stepIndex,
                        Description: matchedStep?.Description ?? $"Bước {stepIndex}",
                        MaxScore: stepMaxScore,
                        AwardedScore: Math.Max(0.0m, stepMaxScore - deduction),
                        Status: status,
                        Feedback: feedback,
                        ConsequentialError: consequentialError,
                        IsFirstMeaningfulError: isFirstMeaningfulError));
                }
            }
            else if (rubric?.Steps != null)
            {
                foreach (var step in rubric.Steps)
                {
                    stepResults.Add(new StepEvaluationResultDto(
                        StepNumber: step.StepNumber,
                        Description: step.Description,
                        MaxScore: step.MaxScore,
                        AwardedScore: step.MaxScore,
                        Status: "passed",
                        Feedback: "Hoàn thành bước này."));
                }
            }

            var aiFeedbackJson = stepResults.Count > 0 
                ? JsonSerializer.Serialize(stepResults, JsonOptions) 
                : null;

            if (answer is null)
            {
                answer = new StudentAnswer
                {
                    AnswerId = Guid.NewGuid(),
                    AttemptId = evt.AttemptId,
                    QuestionId = evt.QuestionId,
                    AnswerText = string.Empty,
                    Score = evt.Score,
                    Feedback = evt.Feedback,
                    AiSuggestedScore = evt.Score,
                    AiFeedbackJson = aiFeedbackJson,
                    GradingStatus = GradingStatuses.AiSuggested,
                    GradedBy = "AI",
                    CreatedAt = now
                };
                attempt.StudentAnswers.Add(answer);
            }
            else
            {
                // Do not overwrite AnswerText if it exists
                answer.Score = evt.Score;
                answer.Feedback = evt.Feedback;
                answer.AiSuggestedScore = evt.Score;
                answer.AiFeedbackJson = aiFeedbackJson;
                answer.GradingStatus = GradingStatuses.AiSuggested;
                answer.GradedBy = "AI";
                answer.UpdatedAt = now;
            }

            // Kiểm tra xem tất cả các câu hỏi trong đề thi đã có điểm chưa
            var allQuestionsGraded = attempt.Assignment.Questions.All(q =>
            {
                var ans = attempt.StudentAnswers.FirstOrDefault(a => a.QuestionId == q.QuestionId);
                return ans?.Score != null;
            });

            if (allQuestionsGraded)
            {
                var totalScore = attempt.StudentAnswers.Sum(a => a.Score ?? 0m);
                attempt.MarkAsGraded(totalScore, DateTime.UtcNow);
                attempt.UpdatedAt = DateTime.UtcNow;
                logger.LogInformation(
                    "All questions graded for AttemptId={AttemptId}. TotalScore={TotalScore}",
                    attempt.AttemptId, totalScore);
            }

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
                evt.AttemptId, evt.QuestionId, evt.Score);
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

            await processedEventRepository.AddAsync(new ProcessedEvent
            {
                EventId = eventIdText,
                EventType = "ESSAY_GRADING_FAILED",
                ProcessedAt = DateTime.UtcNow
            }, cancellationToken);

            await unitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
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
                                if (question != null)
                                {
                                    var rubricDto = BuildRubricDto(item, evt.AssignmentId.Value, qid, question.Score);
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

                    foreach (var item in evt.Rubrics)
                    {
                        if (Guid.TryParse(item.QuestionId, out var qid))
                        {
                            var correction = corrections.FirstOrDefault(c => c.QuestionId == qid);
                            if (correction != null)
                            {
                                var rubricDto = BuildRubricDto(item, evt.AssignmentId, qid, correction.Score);
                                correction.Rubric = JsonSerializer.Serialize(rubricDto, JsonOptions);
                                examImportJobRepository.UpdateCorrection(correction);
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
            IsOfficial: item.IsOfficial,
            SessionInfo: null,
            Steps: steps,
            TotalScore: totalScore,
            UpdatedAt: DateTime.UtcNow,
            CoreConcept: item.CoreConcept,
            FinalAnswer: item.FinalAnswer,
            StrategySteps: item.StrategySteps,
            CommonPitfalls: item.CommonPitfalls,
            Methods: mappedMethods.Count > 0 ? mappedMethods : null);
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

            // Bulk Save scored items for this submission
            if (evt.GradedQuestions != null && evt.GradedQuestions.Count > 0)
            {
                foreach (var item in evt.GradedQuestions)
                {
                    var answer = attempt.StudentAnswers.FirstOrDefault(a => a.QuestionId == item.QuestionId);
                    var question = attempt.Assignment.Questions.FirstOrDefault(q => q.QuestionId == item.QuestionId);

                    RubricDto? rubric = null;
                    if (!string.IsNullOrWhiteSpace(question?.Rubric))
                    {
                        try { rubric = JsonSerializer.Deserialize<RubricDto>(question.Rubric, JsonOptions); } catch { }
                    }

                    var stepResults = new List<StepEvaluationResultDto>();
                    if (item.StepEvaluations != null && item.StepEvaluations.Count > 0)
                    {
                        foreach (var eval in item.StepEvaluations)
                        {
                            var matchedStep = rubric?.Steps?.FirstOrDefault(s => s.StepNumber == eval.StepIndex);
                            var stepMaxScore = matchedStep?.MaxScore ?? eval.Deduction;

                            stepResults.Add(new StepEvaluationResultDto(
                                StepNumber: eval.StepIndex,
                                Description: matchedStep?.Description ?? $"Bước {eval.StepIndex}",
                                MaxScore: stepMaxScore,
                                AwardedScore: Math.Max(0.0m, stepMaxScore - eval.Deduction),
                                Status: eval.Status,
                                Feedback: eval.Feedback ?? string.Empty,
                                ConsequentialError: eval.ConsequentialError,
                                IsFirstMeaningfulError: eval.IsFirstMeaningfulError));
                        }
                    }

                    var aiFeedbackObj = new
                    {
                        suggested_score = item.SuggestedScore,
                        review_status = item.ReviewStatus ?? "AUTO_CONFIRMED",
                        teacher_review_reasons = item.TeacherReviewReasons ?? [],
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
                            Score = item.SuggestedScore,
                            Feedback = null,
                            AiSuggestedScore = item.SuggestedScore,
                            AiFeedbackJson = aiFeedbackJson,
                            GradingStatus = GradingStatuses.AiSuggested,
                            GradedBy = "AI",
                            CreatedAt = now
                        };
                        attempt.StudentAnswers.Add(answer);
                    }
                    else
                    {
                        answer.Score = item.SuggestedScore;
                        answer.AiSuggestedScore = item.SuggestedScore;
                        answer.AiFeedbackJson = aiFeedbackJson;
                        answer.GradingStatus = GradingStatuses.AiSuggested;
                        answer.GradedBy = "AI";
                        answer.UpdatedAt = now;
                    }
                }
            }

            // Check if all questions in the assignment have been graded
            var allQuestionsGraded = attempt.Assignment.Questions.All(q =>
            {
                var ans = attempt.StudentAnswers.FirstOrDefault(a => a.QuestionId == q.QuestionId);
                return ans?.Score != null;
            });

            if (allQuestionsGraded)
            {
                var totalScore = attempt.StudentAnswers.Sum(a => a.Score ?? 0m);
                attempt.MarkAsGraded(totalScore, now);
                attempt.UpdatedAt = now;
                logger.LogInformation("SubmissionId={SubmissionId} fully graded. TotalScore={TotalScore}", evt.SubmissionId, totalScore);
            }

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

            // Notify FE via Realtime SignalR Hub
            try
            {
                var assignmentId = evt.AssignmentId ?? attempt.AssignmentId;
                await realtimePublisher.PublishRubricBatchCompletedAsync(
                    new
                    {
                        assignmentId = assignmentId,
                        jobId = evt.JobId,
                        submissionId = evt.SubmissionId,
                        status = evt.Status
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

    #endregion
}

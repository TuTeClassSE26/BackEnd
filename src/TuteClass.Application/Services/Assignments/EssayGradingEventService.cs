using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Assignments.Models.AiContracts;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Entities.Messaging;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Assignments;

public sealed class EssayGradingEventService(
    IAssignmentRepository assignmentRepository,
    IProcessedEventRepository processedEventRepository,
    IUnitOfWork unitOfWork,
    ILogger<EssayGradingEventService> logger) : IEssayGradingEventService
{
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
            var aiFeedbackJson = evt.StepAlignmentDetails ?? evt.RubricBreakdown;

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
                    CreatedAt = now
                };
                attempt.StudentAnswers.Add(answer);
            }
            else
            {
                answer.Score = evt.Score;
                answer.Feedback = evt.Feedback;
                answer.AiSuggestedScore = evt.Score;
                answer.AiFeedbackJson = aiFeedbackJson;
                answer.GradingStatus = GradingStatuses.AiSuggested;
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
}

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Assignments;
using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Application.Services.Assignments.Models.AiContracts;
using TuteClass.Domain.Entities.Messaging;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Messaging;

namespace TuteClass.Infrastructure.BackgroundServices;

public sealed class OutboxProcessor(
    IOutboxRepository outboxRepository,
    IExamImportJobRepository examImportJobRepository,
    IUnitOfWork unitOfWork,
    IRabbitMqPublisher publisher,
    IOptions<RabbitMqOptions> rabbitOptions,
    ILogger<OutboxProcessor> logger) : IOutboxProcessor
{
    public async Task<int> ProcessBatchAsync(CancellationToken cancellationToken = default)
    {
        var options = rabbitOptions.Value;
        var claimId = Guid.NewGuid();
        var claimedAt = DateTime.UtcNow;
        var messages = await outboxRepository.ClaimPendingMessagesAsync(
            claimId,
            claimedAt,
            claimedAt.AddSeconds(options.OutboxClaimLeaseSeconds),
            options.OutboxBatchSize,
            cancellationToken);

        foreach (var message in messages)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await ProcessMessageAsync(message, claimId, options, cancellationToken);
        }

        return messages.Count;
    }

    private async Task ProcessMessageAsync(
        OutboxMessage message,
        Guid claimId,
        RabbitMqOptions options,
        CancellationToken cancellationToken)
    {
        try
        {
            var routingKey = OutboxRoutingKeyMapper.For(
                message.EventType,
                options.CommandRoutingKey,
                options.EssayGradingCommandRoutingKey);

            await publisher.PublishWithConfirmAsync(
                options.CommandExchangeName,
                routingKey,
                message.EventType,
                message.Payload,
                message.Id,
                message.AggregateId,
                cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(
                ex,
                "Outbox publish failed: OutboxId={OutboxId}, Attempt={Attempt}, MaxAttempts={MaxAttempts}",
                message.Id,
                message.RetryCount + 1,
                options.OutboxMaxRetryCount);

            var safeError = ex is UnroutableRabbitMqMessageException
                ? "RABBITMQ_UNROUTABLE"
                : "RABBITMQ_PUBLISH_FAILED";
            message.MarkAsFailed(
                claimId,
                safeError,
                options.OutboxMaxRetryCount,
                TimeSpan.FromSeconds(options.OutboxRetryDelaySeconds));

            TuteClass.Domain.Entities.Assignments.ExamImportJob? job = null;
            if (message.Status == OutboxMessageStatus.Failed &&
                !string.Equals(message.EventType, QuestionEditAiContract.EventType, StringComparison.Ordinal) &&
                !string.Equals(message.EventType, DocumentPreviewAiContract.EventType, StringComparison.Ordinal) &&
                Guid.TryParse(message.AggregateId, out var jobId))
            {
                job = await examImportJobRepository.GetByIdAsync(jobId, asNoTracking: false, cancellationToken);
                if (job?.Status == ExamImportStatus.Queued)
                {
                    job.MarkAsFailed(
                        ExamImportErrorSanitizer.DispatchFailureCode,
                        ExamImportErrorSanitizer.DispatchFailureMessage);
                }
                else
                {
                    job = null;
                }
            }

            await PersistOutcomeAsync(message, job, cancellationToken);
            return;
        }

        message.MarkAsPublished(claimId);
        await PersistOutcomeAsync(message, null, cancellationToken);
        logger.LogInformation("Outbox message {OutboxId} was confirmed and marked PUBLISHED.", message.Id);
    }

    private async Task PersistOutcomeAsync(
        OutboxMessage message,
        TuteClass.Domain.Entities.Assignments.ExamImportJob? job,
        CancellationToken cancellationToken)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        try
        {
            outboxRepository.Update(message);
            if (job is not null) examImportJobRepository.Update(job);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            try
            {
                await transaction.RollbackAsync(CancellationToken.None);
            }
            catch (Exception rollbackException)
            {
                logger.LogError(rollbackException, "Failed to roll back outbox outcome for OutboxId={OutboxId}", message.Id);
            }

            throw;
        }
    }
}

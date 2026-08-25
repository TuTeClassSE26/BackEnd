using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TuteClass.Application.IRepository;
using TuteClass.Infrastructure.Messaging;

namespace TuteClass.Infrastructure.BackgroundServices;

public sealed class OutboxPublisherBackgroundService(
    IServiceProvider serviceProvider,
    IOptions<RabbitMqOptions> rabbitOptions,
    ILogger<OutboxPublisherBackgroundService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("OutboxPublisherBackgroundService is starting.");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (rabbitOptions.Value.Enabled)
                {
                    await ProcessPendingOutboxMessagesAsync(stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Unhandled error in OutboxPublisherBackgroundService loop.");
            }

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        logger.LogInformation("OutboxPublisherBackgroundService is stopped.");
    }

    private async Task ProcessPendingOutboxMessagesAsync(CancellationToken cancellationToken)
    {
        using var scope = serviceProvider.CreateScope();
        var outboxRepository = scope.ServiceProvider.GetRequiredService<IOutboxRepository>();
        var publisher = scope.ServiceProvider.GetRequiredService<IRabbitMqPublisher>();
        var options = rabbitOptions.Value;

        var pendingMessages = await outboxRepository.GetPendingMessagesAsync(batchSize: 20, cancellationToken);
        if (pendingMessages.Count == 0) return;

        logger.LogInformation("Found {Count} pending outbox messages to publish.", pendingMessages.Count);

        foreach (var message in pendingMessages)
        {
            if (cancellationToken.IsCancellationRequested) break;

            try
            {
                await publisher.PublishWithConfirmAsync(
                    options.ExchangeName,
                    options.CommandRoutingKey,
                    message.EventType,
                    message.Payload,
                    cancellationToken);

                message.MarkAsPublished();
                logger.LogInformation("Outbox message {Id} marked as PUBLISHED.", message.Id);
            }
            catch (Exception ex)
            {
                logger.LogWarning(
                    ex,
                    "Failed to publish outbox message {Id} (Attempt {Attempt}/{MaxRetries}). Error: {Error}",
                    message.Id,
                    message.RetryCount + 1,
                    options.MaxRetryCount,
                    ex.Message);

                message.MarkAsFailed(
                    error: ex.Message,
                    maxRetries: options.MaxRetryCount,
                    retryDelay: TimeSpan.FromSeconds(options.RetryDelaySeconds));
            }

            await outboxRepository.UpdateAsync(message, cancellationToken);
        }
    }
}

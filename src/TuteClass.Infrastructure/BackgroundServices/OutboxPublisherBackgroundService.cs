using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TuteClass.Infrastructure.Messaging;

namespace TuteClass.Infrastructure.BackgroundServices;

public sealed class OutboxPublisherBackgroundService(
    IServiceProvider serviceProvider,
    IOptions<RabbitMqOptions> rabbitOptions,
    ILogger<OutboxPublisherBackgroundService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Outbox publisher is starting.");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (rabbitOptions.Value.Enabled)
                {
                    using var scope = serviceProvider.CreateScope();
                    var processor = scope.ServiceProvider.GetRequiredService<IOutboxProcessor>();
                    await processor.ProcessBatchAsync(stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Unhandled error in the outbox publisher loop.");
            }

            try
            {
                await Task.Delay(rabbitOptions.Value.OutboxPollIntervalMilliseconds, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }

        logger.LogInformation("Outbox publisher is stopped.");
    }
}

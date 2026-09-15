using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Notifications.Dispatch;

namespace TuteClass.Infrastructure.BackgroundServices;

public sealed class NotificationOutboxProcessor(
    IServiceScopeFactory scopeFactory,
    IOptions<NotificationWorkerOptions> options,
    ILogger<NotificationOutboxProcessor> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        if (!settings.Enabled)
        {
            logger.LogInformation("Notification outbox worker is disabled; pending events remain in the database.");
            return;
        }

        var interval = TimeSpan.FromMilliseconds(Math.Max(200, settings.PollIntervalMilliseconds));
        var concurrency = Math.Max(1, settings.Concurrency);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessOnceAsync(concurrency, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Notification outbox worker loop failed.");
            }

            try
            {
                await Task.Delay(interval, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    private async Task ProcessOnceAsync(int concurrency, CancellationToken cancellationToken)
    {
        using var claimScope = scopeFactory.CreateScope();
        var outboxRepository = claimScope.ServiceProvider.GetRequiredService<INotificationOutboxRepository>();
        var dateTime = claimScope.ServiceProvider.GetRequiredService<IDateTime>();
        var settings = options.Value;
        var utcNow = dateTime.UtcNow;
        var claimId = Guid.NewGuid();
        var claimed = await outboxRepository.ClaimDueAsync(
            claimId,
            utcNow,
            utcNow.AddSeconds(Math.Max(15, settings.LeaseSeconds)),
            Math.Max(1, settings.BatchSize),
            cancellationToken);

        if (claimed.Count == 0)
        {
            return;
        }

        await Parallel.ForEachAsync(
            claimed,
            new ParallelOptions
            {
                MaxDegreeOfParallelism = concurrency,
                CancellationToken = cancellationToken
            },
            async (item, token) =>
            {
                using var workScope = scopeFactory.CreateScope();
                var dispatcher = workScope.ServiceProvider.GetRequiredService<INotificationDispatchService>();
                await dispatcher.ProcessAsync(item.NotificationOutboxId, claimId, token);
            });
    }
}

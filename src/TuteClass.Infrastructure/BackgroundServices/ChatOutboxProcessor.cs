using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Communication;

namespace TuteClass.Infrastructure.BackgroundServices;

public sealed class ChatOutboxProcessor(
    IServiceScopeFactory scopeFactory,
    IOptions<ChatWorkerOptions> options,
    ILogger<ChatOutboxProcessor> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        if (!settings.Enabled)
        {
            logger.LogInformation("Chat outbox worker is disabled; pending events remain in the database.");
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
                logger.LogError(exception, "Chat outbox worker loop failed.");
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
        var communicationRepository = claimScope.ServiceProvider.GetRequiredService<ICommunicationRepository>();
        var dateTime = claimScope.ServiceProvider.GetRequiredService<IDateTime>();
        var settings = options.Value;
        var utcNow = dateTime.UtcNow;
        var claimId = Guid.NewGuid();
        var claimed = await communicationRepository.ClaimDueOutboxAsync(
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
                var communicationService = workScope.ServiceProvider.GetRequiredService<ICommunicationService>();
                await communicationService.ProcessChatOutboxAsync(item.ChatOutboxId, claimId, token);
            });
    }
}

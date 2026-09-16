using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TuteClass.Application.Services.Communication;

namespace TuteClass.Infrastructure.BackgroundServices;

public sealed class ChatAttachmentCleanupProcessor(
    IServiceScopeFactory scopeFactory,
    IOptions<ChatWorkerOptions> workerOptions,
    ILogger<ChatAttachmentCleanupProcessor> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!workerOptions.Value.Enabled)
        {
            logger.LogInformation("Chat attachment cleanup is disabled.");
            return;
        }

        var interval = TimeSpan.FromMinutes(5);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var communication = scope.ServiceProvider.GetRequiredService<ICommunicationService>();
                await communication.CleanupExpiredChatAttachmentsAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Chat attachment cleanup loop failed.");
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
}

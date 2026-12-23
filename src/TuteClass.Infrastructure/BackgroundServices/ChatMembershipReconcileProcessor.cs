using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TuteClass.Application.Services.Communication;

namespace TuteClass.Infrastructure.BackgroundServices;

public sealed class ChatMembershipReconcileProcessor(
    IServiceScopeFactory scopeFactory,
    IOptions<ChatWorkerOptions> workerOptions,
    ILogger<ChatMembershipReconcileProcessor> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!workerOptions.Value.Enabled)
        {
            logger.LogInformation("Chat membership reconcile is disabled.");
            return;
        }

        var minutes = Math.Clamp(workerOptions.Value.MembershipReconcileIntervalMinutes, 1, 120);
        var interval = TimeSpan.FromMinutes(minutes);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var communication = scope.ServiceProvider.GetRequiredService<ICommunicationService>();
                await communication.ReconcileChatMembershipAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Chat membership reconcile loop failed.");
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

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Services.AiCredits;

namespace TuteClass.Infrastructure.BackgroundServices;

/// <summary>Returns AI credit holds whose call or job never reported back (crash, lost event).</summary>
public sealed class AiCreditReservationExpiryService(
    IServiceScopeFactory scopeFactory,
    ILogger<AiCreditReservationExpiryService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var credits = scope.ServiceProvider.GetRequiredService<IAiCreditService>();
                await credits.ExpireStaleAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "AI credit reservation expiry failed.");
            }

            await Task.Delay(Interval, stoppingToken);
        }
    }
}

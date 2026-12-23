using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Services.Schedules;

namespace TuteClass.Infrastructure.BackgroundServices;

public sealed class CompletedAttendanceBackgroundService(
    IServiceScopeFactory scopeFactory,
    ILogger<CompletedAttendanceBackgroundService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var service = scope.ServiceProvider.GetRequiredService<IScheduleService>();
                var saved = await service.SaveDefaultAttendanceForCompletedSessionsAsync(stoppingToken);
                if (saved > 0)
                    logger.LogInformation("Saved default attendance for {SessionCount} completed sessions.", saved);
                if (saved == 100) continue; // Drain historical sessions on startup.
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Saving default attendance for completed sessions failed.");
            }

            try { await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
    }
}

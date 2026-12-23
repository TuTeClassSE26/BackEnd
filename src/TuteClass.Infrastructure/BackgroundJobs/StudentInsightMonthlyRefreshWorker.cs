using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Services.Analytics;

namespace TuteClass.Infrastructure.BackgroundJobs;

/// <summary>Checks once a day which students are due for their monthly AI review.</summary>
public sealed class StudentInsightMonthlyRefreshWorker(
    IServiceScopeFactory scopes,
    ILogger<StudentInsightMonthlyRefreshWorker> logger) : BackgroundService
{
    private static readonly TimeSpan StartupDelay = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan Interval = TimeSpan.FromDays(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try { await Task.Delay(StartupDelay, stoppingToken); }
        catch (OperationCanceledException) { return; }

        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                var refreshed = await scope.ServiceProvider
                    .GetRequiredService<StudentInsightMonthlyRefreshService>()
                    .RefreshDueAsync(DateTime.UtcNow, stoppingToken);
                if (refreshed > 0)
                {
                    logger.LogInformation("Monthly AI review refreshed for {Count} students.", refreshed);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogWarning(ex, "Monthly AI review refresh will retry tomorrow"); }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}

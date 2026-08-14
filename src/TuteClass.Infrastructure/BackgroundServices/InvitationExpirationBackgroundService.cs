using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;

namespace TuteClass.Infrastructure.BackgroundServices;

public sealed class InvitationExpirationBackgroundService(
    IServiceScopeFactory scopeFactory,
    IOptions<InvitationExpirationOptions> options,
    ILogger<InvitationExpirationBackgroundService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromMinutes(options.Value.IntervalMinutes);

        while (!stoppingToken.IsCancellationRequested)
        {
            await ExpireInvitationsAsync(stoppingToken);
            await Task.Delay(interval, stoppingToken);
        }
    }

    private async Task ExpireInvitationsAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var dateTime = scope.ServiceProvider.GetRequiredService<IDateTime>();
            var classRepository = scope.ServiceProvider.GetRequiredService<IClassRepository>();
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

            var expiredCount = await classRepository.DeactivateExpiredInvitationsAsync(
                dateTime.UtcNow,
                cancellationToken);

            if (expiredCount == 0)
            {
                return;
            }

            await unitOfWork.SaveChangesAsync(cancellationToken);

            logger.LogInformation(
                "Expired class invitations deactivated; ExpiredCount={ExpiredCount}",
                expiredCount);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Invitation expiration scheduler failed.");
        }
    }
}

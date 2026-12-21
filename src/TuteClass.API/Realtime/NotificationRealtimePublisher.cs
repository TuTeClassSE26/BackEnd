using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using TuteClass.API.Hubs;
using TuteClass.Application.Common.Interfaces;

namespace TuteClass.API.Realtime;

public sealed class NotificationRealtimePublisher(
    IHubContext<AppHub> hubContext,
    ILogger<NotificationRealtimePublisher> logger) : INotificationRealtimePublisher
{
    public Task PublishTuitionChangedAsync(Guid userId, Guid classId, CancellationToken cancellationToken = default)
        => hubContext.Clients.User(userId.ToString()).SendAsync("TuitionChanged", new { classId }, cancellationToken);

    public Task PublishInboxChangedAsync(
        Guid userId,
        Guid eventId,
        CancellationToken cancellationToken = default)
    {
        logger.LogInformation("[SignalR Publisher] Publishing InboxChanged to User={UserId}, EventId={EventId}", userId, eventId);
        return hubContext.Clients.User(userId.ToString())
            .SendAsync(
                "NotificationsChanged",
                new { schemaVersion = 1, eventId },
                cancellationToken);
    }

    public Task PublishAccountLockedAsync(Guid userId, string message, CancellationToken cancellationToken = default)
        => hubContext.Clients.User(userId.ToString())
            .SendAsync("AccountLocked", new { message }, cancellationToken);

    public async Task PublishRubricBatchCompletedAsync(
        object payload,
        CancellationToken cancellationToken = default)
    {
        logger.LogInformation("[SignalR Publisher] Broadcasting SignalR WebSocket payload to Clients.All: {@Payload}", payload);

        await hubContext.Clients.All
            .SendAsync("RubricBatchCompleted", payload, cancellationToken);

    }

    public async Task PublishEssayGradingChangedAsync(object payload, CancellationToken cancellationToken = default)
    {
        await hubContext.Clients.All
            .SendAsync("EssayBatchCompleted", payload, cancellationToken);

        await hubContext.Clients.All
            .SendAsync("EssayBatchGradingCompleted", payload, cancellationToken);

        await hubContext.Clients.All
            .SendAsync("SubmissionGradingCompleted", payload, cancellationToken);

        await hubContext.Clients.All
            .SendAsync("EssayGradingCompleted", payload, cancellationToken);
    }
}

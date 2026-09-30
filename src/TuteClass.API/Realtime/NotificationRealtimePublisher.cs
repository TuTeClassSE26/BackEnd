using Microsoft.AspNetCore.SignalR;
using TuteClass.API.Hubs;
using TuteClass.Application.Common.Interfaces;

namespace TuteClass.API.Realtime;

public sealed class NotificationRealtimePublisher(IHubContext<AppHub> hubContext) : INotificationRealtimePublisher
{
    public Task PublishInboxChangedAsync(
        Guid userId,
        Guid eventId,
        CancellationToken cancellationToken = default)
    {
        return hubContext.Clients.User(userId.ToString())
            .SendAsync(
                "NotificationsChanged",
                new { schemaVersion = 1, eventId },
                cancellationToken);
    }

    public Task PublishRubricBatchCompletedAsync(
        object payload,
        CancellationToken cancellationToken = default)
    {
        return hubContext.Clients.All
            .SendAsync(
                "RubricBatchCompleted",
                payload,
                cancellationToken);
    }
}

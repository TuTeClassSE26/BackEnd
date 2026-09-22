using Microsoft.AspNetCore.SignalR;
using TuteClass.API.Hubs;
using TuteClass.Application.Common.Interfaces;

namespace TuteClass.API.Realtime;

public sealed class ChatRealtimePublisher(IHubContext<AppHub> hubContext) : IChatRealtimePublisher
{
    public Task PublishChatChangedAsync(
        Guid userId,
        ChatChangedNotification notification,
        CancellationToken cancellationToken = default)
    {
        return hubContext.Clients.User(userId.ToString())
            .SendAsync(
                "ChatChanged",
                new
                {
                    schemaVersion = 2,
                    eventId = notification.EventId,
                    conversationId = notification.ConversationId,
                    latestSequence = notification.LatestSequence,
                    changeType = notification.ChangeType,
                    messageId = notification.MessageId
                },
                cancellationToken);
    }

    public Task PublishChatReadChangedAsync(
        Guid userId,
        Guid eventId,
        CancellationToken cancellationToken = default)
    {
        return hubContext.Clients.User(userId.ToString())
            .SendAsync(
                "ChatReadChanged",
                new { schemaVersion = 1, eventId },
                cancellationToken);
    }
}

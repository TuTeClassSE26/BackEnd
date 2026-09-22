using TuteClass.Application.Common.Interfaces;

namespace TuteClass.Infrastructure.Realtime;

public sealed class NoOpChatRealtimePublisher : IChatRealtimePublisher
{
    public Task PublishChatChangedAsync(
        Guid userId,
        ChatChangedNotification notification,
        CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public Task PublishChatReadChangedAsync(
        Guid userId,
        Guid eventId,
        CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}

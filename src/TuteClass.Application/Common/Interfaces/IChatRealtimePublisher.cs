namespace TuteClass.Application.Common.Interfaces;

public sealed record ChatChangedNotification(
    Guid EventId,
    Guid ConversationId,
    string ChangeType,
    long? LatestSequence = null,
    Guid? MessageId = null);

public interface IChatRealtimePublisher
{
    Task PublishChatChangedAsync(
        Guid userId,
        ChatChangedNotification notification,
        CancellationToken cancellationToken = default);

    Task PublishChatReadChangedAsync(Guid userId, Guid eventId, CancellationToken cancellationToken = default);
}

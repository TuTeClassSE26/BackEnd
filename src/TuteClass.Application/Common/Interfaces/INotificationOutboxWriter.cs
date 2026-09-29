namespace TuteClass.Application.Common.Interfaces;

public sealed record NotificationOutboxEnqueueCommand(
    string EventType,
    string OperationKey,
    string Category,
    string Title,
    string Summary,
    string Content,
    string? RelatedName,
    string? RelatedEntityType,
    Guid? RelatedEntityId,
    Guid? ClassId,
    IReadOnlyList<Guid> RecipientUserIds,
    string? EntityVersion = null,
    Guid? ConversationId = null);

public interface INotificationOutboxWriter
{
    Task EnqueueAsync(NotificationOutboxEnqueueCommand command, CancellationToken cancellationToken = default);
}

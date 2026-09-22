using System.Text.Json;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Domain.Entities.Notifications;

namespace TuteClass.Application.Services.Notifications.Outbox;

public sealed class NotificationOutboxWriter(
    INotificationOutboxRepository outboxRepository,
    IDateTime dateTime) : INotificationOutboxWriter
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task EnqueueAsync(
        NotificationOutboxEnqueueCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var recipients = command.RecipientUserIds
            .Where(id => id != Guid.Empty)
            .Distinct()
            .ToList();

        if (recipients.Count == 0)
        {
            return;
        }

        if (await outboxRepository.OperationKeyExistsAsync(command.OperationKey, cancellationToken))
        {
            return;
        }

        var now = dateTime.UtcNow;
        var payload = JsonSerializer.Serialize(
            new NotificationInboxPayload(
                command.Category,
                command.Title,
                command.Summary,
                command.Content,
                command.RelatedName,
                command.RelatedEntityType,
                command.RelatedEntityId,
                command.ClassId,
                command.ConversationId),
            JsonOptions);

        await outboxRepository.AddAsync(
            new NotificationOutbox
            {
                EventType = command.EventType,
                SchemaVersion = 1,
                OperationKey = command.OperationKey,
                EntityVersion = command.EntityVersion,
                RelatedEntityId = command.RelatedEntityId,
                ClassId = command.ClassId,
                RecipientUserIdsJson = JsonSerializer.Serialize(recipients, JsonOptions),
                PayloadJson = payload,
                OccurredAt = now,
                CreatedAt = now
            },
            cancellationToken);
    }
}

public sealed record NotificationInboxPayload(
    string Category,
    string Title,
    string Summary,
    string Content,
    string? RelatedName,
    string? RelatedEntityType,
    Guid? RelatedEntityId,
    Guid? ClassId,
    Guid? ConversationId = null);

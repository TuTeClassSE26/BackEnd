namespace TuteClass.Application.Services.Notifications.Inbox.Models;

public sealed record ListNotificationsInput(
    int Page,
    int PageSize,
    string? Category,
    string? ReadStatus);

public sealed record NotificationDto(
    Guid NotificationId,
    string Category,
    string Title,
    string Summary,
    string Content,
    string? RelatedName,
    DateTime CreatedAt,
    DateTime? ReadAt,
    string? RelatedEntityType = null,
    Guid? RelatedEntityId = null,
    Guid? ClassId = null,
    Guid? ConversationId = null);

public sealed record NotificationListDto(
    IReadOnlyList<NotificationDto> Items,
    int Page,
    int PageSize,
    int TotalCount);

public sealed record UnreadNotificationCountDto(int UnreadCount);

public sealed record MarkNotificationReadResultDto(Guid NotificationId, DateTime ReadAt);

public sealed record MarkAllNotificationsReadResultDto(int UpdatedCount);

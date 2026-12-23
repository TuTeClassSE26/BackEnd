using TuteClass.Application.Services.Notifications.Inbox.Models;

namespace TuteClass.Application.Services.Notifications.Inbox;

public interface INotificationService
{
    Task<NotificationListDto> ListAsync(ListNotificationsInput input, CancellationToken cancellationToken = default);

    Task<UnreadNotificationCountDto> GetUnreadCountAsync(CancellationToken cancellationToken = default);

    Task<NotificationDto> GetByIdAsync(Guid notificationId, CancellationToken cancellationToken = default);

    Task<MarkNotificationReadResultDto> MarkReadAsync(
        Guid notificationId,
        CancellationToken cancellationToken = default);

    Task<MarkAllNotificationsReadResultDto> MarkAllReadAsync(CancellationToken cancellationToken = default);
}

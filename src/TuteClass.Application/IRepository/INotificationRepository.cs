using TuteClass.Domain.Entities.Notifications;

namespace TuteClass.Application.IRepository;

public interface INotificationRepository
{
    Task<(IReadOnlyList<Notification> Items, int TotalCount)> ListForUserAsync(
        Guid userId,
        int skip,
        int take,
        string? category,
        string? readStatus,
        CancellationToken cancellationToken = default);

    Task<int> CountUnreadForUserAsync(Guid userId, CancellationToken cancellationToken = default);

    Task<Notification?> GetByIdForUserAsync(
        Guid notificationId,
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<bool> UserCanViewClassContentAsync(
        Guid userId,
        Guid classId,
        CancellationToken cancellationToken = default);

    Task MarkReadAsync(
        Notification notification,
        DateTime utcNow,
        CancellationToken cancellationToken = default);

    Task<int> MarkAllReadForUserAsync(
        Guid userId,
        DateTime snapshotUtc,
        DateTime utcNow,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Guid>> GetExistingRecipientUserIdsAsync(
        Guid eventId,
        IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken = default);

    Task AddInboxRowsAsync(
        IReadOnlyList<Notification> notifications,
        CancellationToken cancellationToken = default);
}

using Microsoft.EntityFrameworkCore;
using TuteClass.Application.IRepository;
using TuteClass.Domain.Entities.Notifications;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;

namespace TuteClass.Infrastructure.Repositories;

public sealed class NotificationRepository(ApplicationDbContext context) : INotificationRepository
{
    public async Task<(IReadOnlyList<Notification> Items, int TotalCount)> ListForUserAsync(
        Guid userId,
        int skip,
        int take,
        string? category,
        string? readStatus,
        CancellationToken cancellationToken = default)
    {
        var query = context.Notifications.AsNoTracking().Where(n => n.UserId == userId);

        if (!string.IsNullOrWhiteSpace(category))
        {
            query = query.Where(n => n.Category == category);
        }

        if (string.Equals(readStatus, "read", StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(n => n.IsRead);
        }
        else if (string.Equals(readStatus, "unread", StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(n => !n.IsRead);
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(n => n.CreatedAt)
            .ThenByDescending(n => n.NotificationId)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    public Task<int> CountUnreadForUserAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        return context.Notifications
            .AsNoTracking()
            .CountAsync(n => n.UserId == userId && !n.IsRead, cancellationToken);
    }

    public Task<Notification?> GetByIdForUserAsync(
        Guid notificationId,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        return context.Notifications
            .FirstOrDefaultAsync(
                n => n.NotificationId == notificationId && n.UserId == userId,
                cancellationToken);
    }

    public async Task<bool> UserCanViewClassContentAsync(
        Guid userId,
        Guid classId,
        CancellationToken cancellationToken = default)
    {
        var isTeacher = await context.Classes
            .AsNoTracking()
            .AnyAsync(
                c => c.ClassId == classId && c.Teacher.UserId == userId,
                cancellationToken);
        if (isTeacher)
        {
            return true;
        }

        var pending = ClassStudentStatus.Pending.ToString();
        var active = ClassStudentStatus.Active.ToString();
        return await context.ClassStudents
            .AsNoTracking()
            .AnyAsync(
                cs => cs.ClassId == classId
                      && cs.Student.UserId == userId
                      && (cs.Status == active || cs.Status == pending),
                cancellationToken);
    }

    public Task MarkReadAsync(
        Notification notification,
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        if (!notification.IsRead)
        {
            notification.IsRead = true;
            notification.ReadAt = utcNow;
        }

        return Task.CompletedTask;
    }

    public Task<int> MarkAllReadForUserAsync(
        Guid userId,
        DateTime snapshotUtc,
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        return context.Notifications
            .Where(n => n.UserId == userId && !n.IsRead && n.CreatedAt <= snapshotUtc)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(n => n.IsRead, true)
                    .SetProperty(n => n.ReadAt, utcNow)
                    .SetProperty(n => n.UpdatedAt, utcNow),
                cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> GetExistingRecipientUserIdsAsync(
        Guid eventId,
        IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken = default)
    {
        if (userIds.Count == 0)
        {
            return [];
        }

        return await context.Notifications
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(n => n.EventId == eventId && userIds.Contains(n.UserId))
            .Select(n => n.UserId)
            .ToListAsync(cancellationToken);
    }

    public async Task AddInboxRowsAsync(
        IReadOnlyList<Notification> notifications,
        CancellationToken cancellationToken = default)
    {
        if (notifications.Count == 0)
        {
            return;
        }

        await context.Notifications.AddRangeAsync(notifications, cancellationToken);
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            context.ChangeTracker.Clear();
        }
    }

    private static bool IsUniqueViolation(DbUpdateException exception)
        => exception.InnerException?.Message.Contains("UX_Notifications_EventId_UserId", StringComparison.Ordinal) == true
           || exception.InnerException?.Message.Contains("23505", StringComparison.Ordinal) == true;
}

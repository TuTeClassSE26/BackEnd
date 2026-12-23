using FluentValidation;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.Validation;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Notifications.Inbox.Models;
using TuteClass.Domain.Entities.Notifications;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Notifications.Inbox;

public sealed class NotificationService(
    INotificationRepository notificationRepository,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IDateTime dateTime,
    INotificationRealtimePublisher realtimePublisher,
    IValidator<ListNotificationsInput> listValidator) : INotificationService
{
    private const string RestrictedTitle = "Thông báo lớp học";
    private const string RestrictedSummary = "Bạn không còn quyền xem chi tiết thông báo này.";
    private const string RestrictedContent = "Nội dung không còn khả dụng vì bạn không còn quyền với lớp hoặc bài liên quan.";

    public async Task<NotificationListDto> ListAsync(
        ListNotificationsInput input,
        CancellationToken cancellationToken = default)
    {
        var userId = RequireUserId();
        await listValidator.ValidateAndThrowAppAsync(input, cancellationToken);

        var category = string.IsNullOrWhiteSpace(input.Category) ? null : input.Category.Trim();
        var readStatus = string.IsNullOrWhiteSpace(input.ReadStatus) ? "all" : input.ReadStatus.Trim();
        var skip = (input.Page - 1) * input.PageSize;

        var (items, totalCount) = await notificationRepository.ListForUserAsync(
            userId,
            skip,
            input.PageSize,
            category,
            readStatus,
            cancellationToken);

        var mapped = new List<NotificationDto>(items.Count);
        foreach (var item in items)
        {
            mapped.Add(await MapAsync(item, userId, cancellationToken));
        }

        return new NotificationListDto(mapped, input.Page, input.PageSize, totalCount);
    }

    public async Task<UnreadNotificationCountDto> GetUnreadCountAsync(
        CancellationToken cancellationToken = default)
    {
        var userId = RequireUserId();
        var count = await notificationRepository.CountUnreadForUserAsync(userId, cancellationToken);
        return new UnreadNotificationCountDto(count);
    }

    public async Task<NotificationDto> GetByIdAsync(
        Guid notificationId,
        CancellationToken cancellationToken = default)
    {
        var userId = RequireUserId();
        var notification = await notificationRepository.GetByIdForUserAsync(
            notificationId,
            userId,
            cancellationToken)
            ?? throw new NotFoundException("Notification", notificationId);

        return await MapAsync(notification, userId, cancellationToken);
    }

    public async Task<MarkNotificationReadResultDto> MarkReadAsync(
        Guid notificationId,
        CancellationToken cancellationToken = default)
    {
        var userId = RequireUserId();
        var notification = await notificationRepository.GetByIdForUserAsync(
            notificationId,
            userId,
            cancellationToken)
            ?? throw new NotFoundException("Notification", notificationId);

        var utcNow = dateTime.UtcNow;
        var firstRead = !notification.IsRead || notification.ReadAt is null;
        await notificationRepository.MarkReadAsync(notification, utcNow, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var readAt = notification.ReadAt ?? utcNow;
        if (firstRead)
        {
            await realtimePublisher.PublishInboxChangedAsync(
                userId,
                notification.EventId ?? notification.NotificationId,
                cancellationToken);
        }

        return new MarkNotificationReadResultDto(notification.NotificationId, readAt);
    }

    public async Task<MarkAllNotificationsReadResultDto> MarkAllReadAsync(
        CancellationToken cancellationToken = default)
    {
        var userId = RequireUserId();
        var utcNow = dateTime.UtcNow;
        var updated = await notificationRepository.MarkAllReadForUserAsync(
            userId,
            utcNow,
            utcNow,
            cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        if (updated > 0)
        {
            await realtimePublisher.PublishInboxChangedAsync(userId, Guid.NewGuid(), cancellationToken);
        }

        return new MarkAllNotificationsReadResultDto(updated);
    }

    private Guid RequireUserId()
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
        {
            throw new UnauthorizedException();
        }

        return currentUser.UserId.Value;
    }

    private async Task<NotificationDto> MapAsync(
        Notification notification,
        Guid userId,
        CancellationToken cancellationToken)
    {
        var restricted = notification.ClassId is Guid classId
            && !await notificationRepository.UserCanViewClassContentAsync(userId, classId, cancellationToken);

        if (restricted)
        {
            return new NotificationDto(
                notification.NotificationId,
                string.IsNullOrWhiteSpace(notification.Category)
                    ? NotificationCategory.Membership
                    : notification.Category,
                RestrictedTitle,
                RestrictedSummary,
                RestrictedContent,
                null,
                notification.CreatedAt,
                notification.ReadAt);
        }

        Guid? conversationId = null;
        if (string.Equals(notification.Category, NotificationCategory.Chat, StringComparison.Ordinal)
            && Guid.TryParse(notification.Type, out var parsedConversationId))
        {
            conversationId = parsedConversationId;
        }

        return new NotificationDto(
            notification.NotificationId,
            string.IsNullOrWhiteSpace(notification.Category)
                ? NotificationCategory.Membership
                : notification.Category,
            notification.Title,
            string.IsNullOrWhiteSpace(notification.Summary) ? notification.Title : notification.Summary,
            notification.Content,
            notification.RelatedName,
            notification.CreatedAt,
            notification.ReadAt,
            notification.RelatedEntityType,
            notification.RelatedEntityId,
            notification.ClassId,
            conversationId);
    }
}

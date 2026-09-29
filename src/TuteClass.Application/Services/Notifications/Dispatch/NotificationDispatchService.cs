using System.Text.Json;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Notifications.Outbox;
using TuteClass.Domain.Entities.Notifications;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Notifications.Dispatch;

public interface INotificationDispatchService
{
    Task ProcessAsync(Guid notificationOutboxId, Guid claimId, CancellationToken cancellationToken = default);
}

public sealed class NotificationDispatchService(
    INotificationOutboxRepository outboxRepository,
    INotificationRepository notificationRepository,
    IClassRepository classRepository,
    IUnitOfWork unitOfWork,
    IDateTime dateTime,
    INotificationRealtimePublisher realtimePublisher,
    ILogger<NotificationDispatchService> logger) : INotificationDispatchService
{
    private const int FanOutBatchSize = 100;
    private const int MaxAttempts = 5;
    private static readonly TimeSpan[] RetryDelays =
    [
        TimeSpan.FromSeconds(5),
        TimeSpan.FromSeconds(30),
        TimeSpan.FromMinutes(2),
        TimeSpan.FromMinutes(10),
        TimeSpan.FromMinutes(30)
    ];

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task ProcessAsync(
        Guid notificationOutboxId,
        Guid claimId,
        CancellationToken cancellationToken = default)
    {
        var item = await outboxRepository.GetOwnedAsync(notificationOutboxId, claimId, cancellationToken);
        if (item is null)
        {
            return;
        }

        try
        {
            var recipientIds = JsonSerializer.Deserialize<List<Guid>>(item.RecipientUserIdsJson, JsonOptions) ?? [];
            var payload = JsonSerializer.Deserialize<NotificationInboxPayload>(item.PayloadJson, JsonOptions)
                ?? throw new InvalidOperationException("NOTIFICATION_PAYLOAD_INVALID");

            var teacherUserId = item.ClassId is Guid classId
                ? await classRepository.GetTeacherUserIdForClassAsync(classId, cancellationToken)
                : null;
            var activeStudents = item.ClassId is Guid classForStudents
                ? await classRepository.GetActiveStudentUserIdsForClassAsync(classForStudents, cancellationToken) ?? []
                : [];

            var eligible = NotificationRecipientPolicy.FilterEligible(
                item.EventType,
                recipientIds,
                teacherUserId,
                activeStudents);

            var alreadyWritten = await notificationRepository.GetExistingRecipientUserIdsAsync(
                item.EventId,
                eligible,
                cancellationToken);
            var remaining = eligible.Except(alreadyWritten).ToList();

            for (var offset = 0; offset < remaining.Count; offset += FanOutBatchSize)
            {
                var batch = remaining.Skip(offset).Take(FanOutBatchSize).ToList();
                var rows = batch.Select(userId => new Notification
                {
                    UserId = userId,
                    EventId = item.EventId,
                    Title = payload.Title,
                    Summary = payload.Summary,
                    Content = payload.Content,
                    Category = payload.Category,
                    Type = payload.ConversationId is Guid conversationId
                        ? conversationId.ToString("D")
                        : payload.Category,
                    RelatedName = payload.RelatedName,
                    RelatedEntityType = payload.RelatedEntityType,
                    RelatedEntityId = payload.RelatedEntityId,
                    ClassId = payload.ClassId ?? item.ClassId,
                    CreatedAt = item.OccurredAt
                }).ToList();

                await notificationRepository.AddInboxRowsAsync(rows, cancellationToken);
            }

            item.MarkCompleted(claimId, dateTime.UtcNow);
            await unitOfWork.SaveChangesAsync(cancellationToken);

            foreach (var userId in eligible)
            {
                try
                {
                    await realtimePublisher.PublishInboxChangedAsync(userId, item.EventId, cancellationToken);
                }
                catch (Exception exception)
                {
                    logger.LogWarning(
                        exception,
                        "SignalR notify failed after inbox commit; EventId={EventId}",
                        item.EventId);
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            var errorCode = exception.GetType().Name;
            if (errorCode.Length > 80)
            {
                errorCode = errorCode[..80];
            }

            logger.LogError(
                exception,
                "Notification outbox processing failed; OutboxId={OutboxId}, EventType={EventType}, ErrorCode={ErrorCode}",
                item.NotificationOutboxId,
                item.EventType,
                errorCode);

            var delayIndex = Math.Clamp(item.AttemptCount, 0, RetryDelays.Length - 1);
            var jitter = TimeSpan.FromMilliseconds(Random.Shared.Next(0, 1500));
            item.MarkRetryOrFailed(
                claimId,
                errorCode,
                dateTime.UtcNow,
                RetryDelays[delayIndex] + jitter,
                MaxAttempts);

            if (item.Status == NotificationOutboxStatus.Failed)
            {
                logger.LogError(
                    "Notification outbox marked Failed; OutboxId={OutboxId}, ErrorCode={ErrorCode}, AttemptCount={AttemptCount}",
                    item.NotificationOutboxId,
                    item.ErrorCode,
                    item.AttemptCount);
            }

            await unitOfWork.SaveChangesAsync(CancellationToken.None);
        }
    }
}

using TuteClass.Domain.Enums;

namespace TuteClass.Domain.Entities.Notifications;

public class NotificationOutbox
{
    public Guid NotificationOutboxId { get; set; } = Guid.NewGuid();

    public Guid EventId { get; set; } = Guid.NewGuid();

    public string EventType { get; set; } = string.Empty;

    public int SchemaVersion { get; set; } = 1;

    public string OperationKey { get; set; } = string.Empty;

    public string? EntityVersion { get; set; }

    public Guid? RelatedEntityId { get; set; }

    public Guid? ClassId { get; set; }

    public string RecipientUserIdsJson { get; set; } = "[]";

    public string PayloadJson { get; set; } = "{}";

    public DateTime OccurredAt { get; set; } = DateTime.UtcNow;

    public string Status { get; set; } = NotificationOutboxStatus.Pending;

    public int AttemptCount { get; set; }

    public DateTime? NextAttemptAt { get; set; }

    public Guid? ClaimId { get; set; }

    public DateTime? LeaseExpiresAt { get; set; }

    public string? ErrorCode { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime? UpdatedAt { get; set; }

    public bool IsOwnedBy(Guid claimId)
        => Status == NotificationOutboxStatus.Processing && ClaimId == claimId;

    public void MarkCompleted(Guid claimId, DateTime utcNow)
    {
        EnsureOwner(claimId);
        Status = NotificationOutboxStatus.Completed;
        ClaimId = null;
        LeaseExpiresAt = null;
        ErrorCode = null;
        NextAttemptAt = null;
        UpdatedAt = utcNow;
    }

    public void MarkRetryOrFailed(
        Guid claimId,
        string errorCode,
        DateTime utcNow,
        TimeSpan retryDelay,
        int maxAttempts)
    {
        EnsureOwner(claimId);
        AttemptCount++;
        ErrorCode = errorCode;
        ClaimId = null;
        LeaseExpiresAt = null;
        UpdatedAt = utcNow;

        if (AttemptCount >= maxAttempts)
        {
            Status = NotificationOutboxStatus.Failed;
            NextAttemptAt = null;
            return;
        }

        Status = NotificationOutboxStatus.Pending;
        NextAttemptAt = utcNow.Add(retryDelay);
    }

    private void EnsureOwner(Guid claimId)
    {
        if (!IsOwnedBy(claimId))
        {
            throw new InvalidOperationException("Notification outbox row is not owned by the active worker claim.");
        }
    }
}

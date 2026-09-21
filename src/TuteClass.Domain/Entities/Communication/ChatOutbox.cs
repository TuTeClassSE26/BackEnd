using TuteClass.Domain.Enums;

namespace TuteClass.Domain.Entities.Communication;

public class ChatOutbox
{
    public Guid ChatOutboxId { get; set; } = Guid.NewGuid();

    public Guid EventId { get; set; } = Guid.NewGuid();

    public Guid ConversationId { get; set; }

    public string EventType { get; set; } = string.Empty;

    public int SchemaVersion { get; set; } = 1;

    public string OperationKey { get; set; } = string.Empty;

    public string RecipientUserIdsJson { get; set; } = "[]";

    public string PayloadJson { get; set; } = "{}";

    public DateTime OccurredAt { get; set; } = DateTime.UtcNow;

    public string Status { get; set; } = ChatOutboxStatus.Pending;

    public int AttemptCount { get; set; }

    public DateTime? NextAttemptAt { get; set; }

    public Guid? ClaimId { get; set; }

    public DateTime? LeaseExpiresAt { get; set; }

    public string? ErrorCode { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime? UpdatedAt { get; set; }

    public ChatConversation Conversation { get; set; } = null!;

    public bool IsOwnedBy(Guid claimId)
        => Status == ChatOutboxStatus.Processing && ClaimId == claimId;

    public void MarkCompleted(Guid claimId, DateTime utcNow)
    {
        EnsureOwner(claimId);
        Status = ChatOutboxStatus.Completed;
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
            Status = ChatOutboxStatus.Failed;
            NextAttemptAt = null;
            return;
        }

        Status = ChatOutboxStatus.Pending;
        NextAttemptAt = utcNow.Add(retryDelay);
    }

    private void EnsureOwner(Guid claimId)
    {
        if (!IsOwnedBy(claimId))
        {
            throw new InvalidOperationException("Chat outbox row is not owned by the active worker claim.");
        }
    }
}

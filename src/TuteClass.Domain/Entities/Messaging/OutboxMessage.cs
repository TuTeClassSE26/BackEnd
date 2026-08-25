using TuteClass.Domain.Enums;

namespace TuteClass.Domain.Entities.Messaging;

public class OutboxMessage
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string EventType { get; set; } = string.Empty;

    public string AggregateId { get; set; } = string.Empty;

    public string Payload { get; set; } = string.Empty;

    public OutboxMessageStatus Status { get; set; } = OutboxMessageStatus.Pending;

    public int RetryCount { get; set; }

    public string? LastError { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime? PublishedAt { get; set; }

    public DateTime? NextRetryAt { get; set; }

    public Guid? ClaimId { get; set; }

    public DateTime? ClaimExpiresAt { get; set; }

    public Guid ConcurrencyToken { get; set; } = Guid.NewGuid();

    public bool IsClaimedBy(Guid claimId)
        => Status == OutboxMessageStatus.Publishing && ClaimId == claimId;

    public void MarkAsPublished(Guid claimId)
    {
        EnsureClaimOwner(claimId);
        Status = OutboxMessageStatus.Published;
        PublishedAt = DateTime.UtcNow;
        NextRetryAt = null;
        LastError = null;
        ClaimId = null;
        ClaimExpiresAt = null;
    }

    public void MarkAsFailed(
        Guid claimId,
        string safeError,
        int maxRetries = 3,
        TimeSpan? retryDelay = null)
    {
        EnsureClaimOwner(claimId);

        RetryCount++;
        LastError = string.IsNullOrWhiteSpace(safeError)
            ? "RabbitMQ publish failed."
            : safeError[..Math.Min(safeError.Length, 2000)];
        ClaimId = null;
        ClaimExpiresAt = null;

        if (RetryCount >= maxRetries)
        {
            Status = OutboxMessageStatus.Failed;
            NextRetryAt = null;
        }
        else
        {
            Status = OutboxMessageStatus.Pending;
            var delay = retryDelay ?? TimeSpan.FromSeconds(Math.Pow(2, RetryCount) * 2);
            NextRetryAt = DateTime.UtcNow.Add(delay);
        }
    }

    private void EnsureClaimOwner(Guid claimId)
    {
        if (!IsClaimedBy(claimId))
        {
            throw new InvalidOperationException("Outbox message is not owned by the active publisher claim.");
        }
    }
}

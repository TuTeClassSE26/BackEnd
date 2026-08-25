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

    public void MarkAsPublished()
    {
        Status = OutboxMessageStatus.Published;
        PublishedAt = DateTime.UtcNow;
        LastError = null;
    }

    public void MarkAsFailed(string error, int maxRetries = 3, TimeSpan? retryDelay = null)
    {
        RetryCount++;
        LastError = error;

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
}

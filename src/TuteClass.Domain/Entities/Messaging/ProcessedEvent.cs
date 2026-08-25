namespace TuteClass.Domain.Entities.Messaging;

public class ProcessedEvent
{
    public string EventId { get; set; } = string.Empty;

    public Guid JobId { get; set; }

    public string EventType { get; set; } = string.Empty;

    public DateTime ProcessedAt { get; set; } = DateTime.UtcNow;
}

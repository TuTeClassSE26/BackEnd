using TuteClass.Domain.Common;

namespace TuteClass.Domain.Entities.Notifications;

public class Notification : SoftDeletableEntity
{
    public Guid NotificationId { get; set; } = Guid.NewGuid();

    public Guid UserId { get; set; }

    public Guid? EventId { get; set; }

    public string Title { get; set; } = string.Empty;

    public string Summary { get; set; } = string.Empty;

    public string Content { get; set; } = string.Empty;

    public string Category { get; set; } = string.Empty;

    public string Type { get; set; } = string.Empty;

    public string? RelatedName { get; set; }

    public string? RelatedEntityType { get; set; }

    public Guid? RelatedEntityId { get; set; }

    public Guid? ClassId { get; set; }

    public bool IsRead { get; set; }

    public DateTime? ReadAt { get; set; }

    public User User { get; set; } = null!;
}

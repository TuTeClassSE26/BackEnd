using TuteClass.Domain.Common;

namespace TuteClass.Domain.Entities.Communication;

public class Notification : SoftDeletableEntity
{
    public Guid NotificationId { get; set; } = Guid.NewGuid();

    public Guid UserId { get; set; }

    public string Title { get; set; } = string.Empty;

    public string Content { get; set; } = string.Empty;

    public string Type { get; set; } = string.Empty;

    public bool IsRead { get; set; }

    public DateTime? ReadAt { get; set; }

    public User User { get; set; } = null!;
}

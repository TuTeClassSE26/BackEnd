using TuteClass.Domain.Common;

namespace TuteClass.Domain.Entities.Communication;

public class NotificationTemplate : SoftDeletableEntity
{
    public Guid TemplateId { get; set; } = Guid.NewGuid();

    public string Name { get; set; } = string.Empty;

    public string Subject { get; set; } = string.Empty;

    public string Content { get; set; } = string.Empty;
}

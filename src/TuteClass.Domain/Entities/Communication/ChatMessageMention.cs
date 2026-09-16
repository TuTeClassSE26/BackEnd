using TuteClass.Domain.Common;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Domain.Entities.Communication;

public class ChatMessageMention : AuditableEntity
{
    public Guid MessageMentionId { get; set; } = Guid.NewGuid();

    public Guid MessageId { get; set; }

    public Guid MentionedUserId { get; set; }

    public ChatMessage Message { get; set; } = null!;

    public User MentionedUser { get; set; } = null!;
}

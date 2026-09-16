using TuteClass.Domain.Common;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Domain.Entities.Communication;

public class ChatReaction : AuditableEntity
{
    public Guid ReactionId { get; set; } = Guid.NewGuid();

    public Guid MessageId { get; set; }

    public Guid UserId { get; set; }

    public string EmojiCode { get; set; } = string.Empty;

    public ChatMessage Message { get; set; } = null!;

    public User User { get; set; } = null!;
}

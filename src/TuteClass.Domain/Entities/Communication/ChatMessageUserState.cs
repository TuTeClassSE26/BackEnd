using TuteClass.Domain.Common;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Domain.Entities.Communication;

public class ChatMessageUserState : AuditableEntity
{
    public Guid MessageUserStateId { get; set; } = Guid.NewGuid();

    public Guid MessageId { get; set; }

    public Guid UserId { get; set; }

    public DateTime HiddenAt { get; set; }

    public ChatMessage Message { get; set; } = null!;

    public User User { get; set; } = null!;
}

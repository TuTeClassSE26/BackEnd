using TuteClass.Domain.Common;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Domain.Entities.Communication;

public class ChatReadState : AuditableEntity
{
    public Guid ReadStateId { get; set; } = Guid.NewGuid();

    public Guid ConversationId { get; set; }

    public Guid UserId { get; set; }

    public long LastReadSequence { get; set; }

    public ChatConversation Conversation { get; set; } = null!;

    public User User { get; set; } = null!;
}

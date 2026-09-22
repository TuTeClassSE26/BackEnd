using TuteClass.Domain.Common;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Domain.Entities.Communication;

public class ChatMessagePin : AuditableEntity
{
    public Guid MessagePinId { get; set; } = Guid.NewGuid();

    public Guid ConversationId { get; set; }

    public Guid MessageId { get; set; }

    public int Slot { get; set; }

    public Guid PinnedByUserId { get; set; }

    public DateTime PinnedAt { get; set; }

    public DateTime? UnpinnedAt { get; set; }

    public Guid? UnpinnedByUserId { get; set; }

    public ChatConversation Conversation { get; set; } = null!;

    public ChatMessage Message { get; set; } = null!;

    public User PinnedBy { get; set; } = null!;

    public User? UnpinnedBy { get; set; }
}

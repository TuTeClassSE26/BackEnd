using TuteClass.Domain.Common;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Domain.Entities.Communication;

public class ChatMessage : AuditableEntity
{
    public Guid MessageId { get; set; } = Guid.NewGuid();

    public Guid ConversationId { get; set; }

    public long Sequence { get; set; }

    public Guid SenderUserId { get; set; }

    public Guid ClientMessageId { get; set; }

    public string? Text { get; set; }

    public string Kind { get; set; } = string.Empty;

    public DateTime SentAt { get; set; }

    public string? ContentParts { get; set; }

    public Guid? ReplyToMessageId { get; set; }

    public DateTime? RetractedAt { get; set; }

    public Guid? RetractedByUserId { get; set; }

    public ChatConversation Conversation { get; set; } = null!;

    public User Sender { get; set; } = null!;

    public ChatMessage? ReplyToMessage { get; set; }

    public User? RetractedBy { get; set; }

    public ICollection<ChatAttachment> Attachments { get; set; } = [];

    public ICollection<ChatReaction> Reactions { get; set; } = [];

    public ICollection<ChatMessageMention> Mentions { get; set; } = [];

    public ICollection<ChatMessageUserState> UserStates { get; set; } = [];

    public ICollection<ChatMessagePin> Pins { get; set; } = [];

    public ICollection<ChatMessageLink> Links { get; set; } = [];
}

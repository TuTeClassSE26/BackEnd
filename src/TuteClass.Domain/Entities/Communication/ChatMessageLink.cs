using TuteClass.Domain.Common;

namespace TuteClass.Domain.Entities.Communication;

public class ChatMessageLink : AuditableEntity
{
    public Guid MessageLinkId { get; set; } = Guid.NewGuid();

    public Guid ConversationId { get; set; }

    public Guid MessageId { get; set; }

    public string Url { get; set; } = string.Empty;

    public string Host { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public ChatConversation Conversation { get; set; } = null!;

    public ChatMessage Message { get; set; } = null!;
}

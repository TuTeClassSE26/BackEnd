using TuteClass.Domain.Common;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Domain.Entities.Communication;

public class ChatConversation : AuditableEntity
{
    public Guid ConversationId { get; set; } = Guid.NewGuid();

    public Guid ClassId { get; set; }

    public string Kind { get; set; } = string.Empty;

    public Guid? TeacherUserId { get; set; }

    public Guid? StudentUserId { get; set; }

    public string Status { get; set; } = string.Empty;

    public long LastSequence { get; set; }

    public ClassEntity Class { get; set; } = null!;

    public User? TeacherUser { get; set; }

    public User? StudentUser { get; set; }

    public ICollection<ChatMembershipPeriod> MembershipPeriods { get; set; } = [];

    public ICollection<ChatMessage> Messages { get; set; } = [];

    public ICollection<ChatReadState> ReadStates { get; set; } = [];

    public ICollection<ChatAttachment> Attachments { get; set; } = [];

    public ICollection<ChatMessagePin> Pins { get; set; } = [];

    public ICollection<ChatMessageLink> MessageLinks { get; set; } = [];
}

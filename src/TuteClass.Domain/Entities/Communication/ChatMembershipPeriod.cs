using TuteClass.Domain.Common;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Domain.Entities.Communication;

public class ChatMembershipPeriod : AuditableEntity
{
    public Guid MembershipPeriodId { get; set; } = Guid.NewGuid();

    public Guid ConversationId { get; set; }

    public Guid UserId { get; set; }

    public Guid? ClassStudentId { get; set; }

    public long StartSequence { get; set; }

    public long? EndSequence { get; set; }

    public DateTime JoinedAt { get; set; }

    public DateTime? ExitedAt { get; set; }

    public string? ExitReason { get; set; }

    public DateTime? HistoryRevokedAt { get; set; }

    public ChatConversation Conversation { get; set; } = null!;

    public User User { get; set; } = null!;

    public ClassStudent? ClassStudent { get; set; }
}

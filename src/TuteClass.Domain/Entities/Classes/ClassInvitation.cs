using TuteClass.Domain.Common;

namespace TuteClass.Domain.Entities.Classes;

public class ClassInvitation : SoftDeletableEntity
{
    public Guid InvitationId { get; set; } = Guid.NewGuid();

    public Guid ClassId { get; set; }

    public string InviteCode { get; set; } = string.Empty;

    public string InviteToken { get; set; } = string.Empty;

    public int? MaxUses { get; set; }

    public int UsedCount { get; set; }

    public DateTime? ExpiresAt { get; set; }

    public bool IsActive { get; set; }

    public Guid CreatedByUserId { get; set; }

    public ClassEntity Class { get; set; } = null!;

    public User CreatedByUser { get; set; } = null!;
}

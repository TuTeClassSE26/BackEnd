using TuteClass.Domain.Common;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Domain.Entities.Communication;

public class ChatUserPreferences : AuditableEntity
{
    public Guid UserPreferenceId { get; set; } = Guid.NewGuid();

    public Guid UserId { get; set; }

    public bool SoundEnabled { get; set; }

    public bool DoNotDisturb { get; set; }

    public User User { get; set; } = null!;
}

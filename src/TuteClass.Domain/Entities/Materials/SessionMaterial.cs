using TuteClass.Domain.Entities.Schedules;

namespace TuteClass.Domain.Entities.Materials;

public sealed class SessionMaterial
{
    public Guid SessionId { get; set; }
    public ClassSession Session { get; set; } = null!;
    public Guid MaterialId { get; set; }
    public LearningMaterial Material { get; set; } = null!;
}

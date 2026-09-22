using TuteClass.Domain.Common;

namespace TuteClass.Domain.Entities.Classes;

public class ClassStudent : SoftDeletableEntity
{
    public Guid ClassStudentId { get; set; } = Guid.NewGuid();

    public Guid ClassId { get; set; }

    public Guid StudentId { get; set; }

    public DateTime JoinedAt { get; set; }

    public string Status { get; set; } = string.Empty;

    public ClassEntity Class { get; set; } = null!;

    public StudentProfile Student { get; set; } = null!;

    public ICollection<ChatMembershipPeriod> ChatMembershipPeriods { get; set; } = [];
}

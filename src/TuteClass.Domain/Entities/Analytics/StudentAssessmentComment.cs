using TuteClass.Domain.Common;
using TuteClass.Domain.Entities.Subjects;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Domain.Entities.Analytics;

/// <summary>
/// Cached AI comment for one student in one subject. Numbers are recomputed; only prose is stored.
/// </summary>
public class StudentAssessmentComment : SoftDeletableEntity
{
    public Guid CommentId { get; set; } = Guid.NewGuid();

    public Guid StudentId { get; set; }

    public Guid SubjectId { get; set; }

    public string InputHash { get; set; } = string.Empty;

    public string OutputJson { get; set; } = string.Empty;

    public DateTime GeneratedAt { get; set; }

    public StudentProfile Student { get; set; } = null!;

    public Subject Subject { get; set; } = null!;
}

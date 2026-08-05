using TuteClass.Domain.Common;

namespace TuteClass.Domain.Entities.Assignments;

public class AssignmentAttempt : SoftDeletableEntity
{
    public Guid AttemptId { get; set; } = Guid.NewGuid();

    public Guid AssignmentId { get; set; }

    public Guid StudentId { get; set; }

    public DateTime StartedAt { get; set; }

    public DateTime? SubmittedAt { get; set; }

    public decimal? Score { get; set; }

    public string Status { get; set; } = string.Empty;

    public Assignment Assignment { get; set; } = null!;

    public StudentProfile Student { get; set; } = null!;

    public ICollection<StudentAnswer> StudentAnswers { get; set; } = [];
}

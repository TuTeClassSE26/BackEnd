using TuteClass.Domain.Common;

namespace TuteClass.Domain.Entities.Assignments;

public class Grade : SoftDeletableEntity
{
    public Guid GradeId { get; set; } = Guid.NewGuid();

    public Guid SubmissionId { get; set; }

    public decimal Score { get; set; }

    public decimal? MaxScore { get; set; }

    public string? Feedback { get; set; }

    public Guid? GradedByTeacherId { get; set; }

    public DateTime? GradedAt { get; set; }

    public AssignmentSubmission Submission { get; set; } = null!;

    public TeacherProfile? GradedByTeacher { get; set; }
}

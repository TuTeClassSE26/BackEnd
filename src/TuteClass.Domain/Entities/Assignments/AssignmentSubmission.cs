using TuteClass.Domain.Common;

namespace TuteClass.Domain.Entities.Assignments;

public class AssignmentSubmission : SoftDeletableEntity
{
    public Guid SubmissionId { get; set; } = Guid.NewGuid();

    public Guid AssignmentId { get; set; }

    public Guid StudentId { get; set; }

    public string? Content { get; set; }

    public string? FileUrl { get; set; }

    public string? FileName { get; set; }

    public string Status { get; set; } = string.Empty;

    public DateTime? SubmittedAt { get; set; }

    public string? AIReview { get; set; }

    public decimal? SimilarityScore { get; set; }

    public string? TeacherFeedback { get; set; }

    public Assignment Assignment { get; set; } = null!;

    public StudentProfile Student { get; set; } = null!;

    public Grade? Grade { get; set; }
}

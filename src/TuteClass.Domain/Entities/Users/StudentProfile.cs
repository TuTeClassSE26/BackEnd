using TuteClass.Domain.Common;

namespace TuteClass.Domain.Entities.Users;

public class StudentProfile : SoftDeletableEntity
{
    public Guid StudentId { get; set; } = Guid.NewGuid();

    public Guid UserId { get; set; }

    public DateTime? DateOfBirth { get; set; }

    public string? SchoolName { get; set; }

    public string? ParentName { get; set; }

    public string? ParentPhone { get; set; }

    public User User { get; set; } = null!;

    public ICollection<ClassStudent> ClassStudents { get; set; } = [];

    public ICollection<Attendance> Attendances { get; set; } = [];

    public ICollection<AssignmentSubmission> AssignmentSubmissions { get; set; } = [];

    public ICollection<AssignmentAttempt> AssignmentAttempts { get; set; } = [];

    public ICollection<TuitionInvoice> TuitionInvoices { get; set; } = [];

    public ICollection<StudentTopicPerformance> StudentTopicPerformances { get; set; } = [];

    public ICollection<StudentRiskAlert> StudentRiskAlerts { get; set; } = [];
}

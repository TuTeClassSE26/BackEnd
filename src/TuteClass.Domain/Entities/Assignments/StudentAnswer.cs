using TuteClass.Domain.Common;

namespace TuteClass.Domain.Entities.Assignments;

public class StudentAnswer : SoftDeletableEntity
{
    public Guid AnswerId { get; set; } = Guid.NewGuid();

    public Guid AttemptId { get; set; }

    public Guid QuestionId { get; set; }

    public string? AnswerText { get; set; }

    public Guid? SelectedOptionId { get; set; }

    public decimal? Score { get; set; }

    public string? Feedback { get; set; }

    public AssignmentAttempt Attempt { get; set; } = null!;

    public AssignmentQuestion Question { get; set; } = null!;

    public AssignmentQuestionOption? SelectedOption { get; set; }

    public ICollection<StudentAnswerAttachment> Attachments { get; set; } = [];
}

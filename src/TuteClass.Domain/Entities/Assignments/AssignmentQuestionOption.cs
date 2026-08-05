using TuteClass.Domain.Common;

namespace TuteClass.Domain.Entities.Assignments;

public class AssignmentQuestionOption : SoftDeletableEntity
{
    public Guid OptionId { get; set; } = Guid.NewGuid();

    public Guid QuestionId { get; set; }

    public string Content { get; set; } = string.Empty;

    public bool IsCorrect { get; set; }

    public int? OrderIndex { get; set; }

    public AssignmentQuestion Question { get; set; } = null!;

    public ICollection<StudentAnswer> SelectedAnswers { get; set; } = [];
}

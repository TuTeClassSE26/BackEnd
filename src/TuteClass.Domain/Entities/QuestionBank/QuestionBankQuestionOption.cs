using TuteClass.Domain.Common;

namespace TuteClass.Domain.Entities.QuestionBank;

public class QuestionBankQuestionOption : SoftDeletableEntity
{
    public Guid BankOptionId { get; set; } = Guid.NewGuid();

    public Guid BankQuestionId { get; set; }

    public string Content { get; set; } = string.Empty;

    public bool IsCorrect { get; set; }

    public int? OrderIndex { get; set; }

    public QuestionBankQuestion BankQuestion { get; set; } = null!;
}

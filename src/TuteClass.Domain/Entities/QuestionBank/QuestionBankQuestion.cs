using TuteClass.Domain.Common;

namespace TuteClass.Domain.Entities.QuestionBank;

public class QuestionBankQuestion : SoftDeletableEntity
{
    public Guid BankQuestionId { get; set; } = Guid.NewGuid();

    public Guid BankItemId { get; set; }

    public string QuestionType { get; set; } = string.Empty;

    public string Content { get; set; } = string.Empty;

    public decimal Score { get; set; }

    public int OrderIndex { get; set; }

    public QuestionBankItem BankItem { get; set; } = null!;

    public ICollection<QuestionBankQuestionOption> Options { get; set; } = [];
}

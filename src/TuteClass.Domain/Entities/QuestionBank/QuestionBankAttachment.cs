using TuteClass.Domain.Common;

namespace TuteClass.Domain.Entities.QuestionBank;

public class QuestionBankAttachment : SoftDeletableEntity
{
    public Guid BankAttachmentId { get; set; } = Guid.NewGuid();

    public Guid BankItemId { get; set; }

    public string FileUrl { get; set; } = string.Empty;

    public string FileName { get; set; } = string.Empty;

    public string FileType { get; set; } = string.Empty;

    public QuestionBankItem BankItem { get; set; } = null!;
}

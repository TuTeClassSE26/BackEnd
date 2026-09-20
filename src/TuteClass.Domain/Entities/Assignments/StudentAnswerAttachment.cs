using TuteClass.Domain.Common;

namespace TuteClass.Domain.Entities.Assignments;

public class StudentAnswerAttachment : SoftDeletableEntity
{
    public Guid AttachmentId { get; set; } = Guid.NewGuid();

    public Guid AnswerId { get; set; }

    public string FileName { get; set; } = string.Empty;

    public string OriginalName { get; set; } = string.Empty;

    public string ContentType { get; set; } = string.Empty;

    public string ObjectKey { get; set; } = string.Empty;

    public string? PreviewKey { get; set; }

    public long SizeBytes { get; set; }

    public StudentAnswer Answer { get; set; } = null!;
}

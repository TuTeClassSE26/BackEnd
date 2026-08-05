using TuteClass.Domain.Common;

namespace TuteClass.Domain.Entities.Assignments;

public class AssignmentAttachment : SoftDeletableEntity
{
    public Guid AttachmentId { get; set; } = Guid.NewGuid();

    public Guid AssignmentId { get; set; }

    public string FileUrl { get; set; } = string.Empty;

    public string FileName { get; set; } = string.Empty;

    public string FileType { get; set; } = string.Empty;

    public Assignment Assignment { get; set; } = null!;
}

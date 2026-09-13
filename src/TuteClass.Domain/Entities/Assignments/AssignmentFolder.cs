using TuteClass.Domain.Common;

namespace TuteClass.Domain.Entities.Assignments;

public sealed class AssignmentFolder : AuditableEntity
{
    public Guid FolderId { get; set; } = Guid.NewGuid();
    public Guid TeacherId { get; set; }
    public Guid? ParentFolderId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string NormalizedName { get; set; } = string.Empty;
    public Guid ConcurrencyToken { get; set; } = Guid.NewGuid();
    public TeacherProfile Teacher { get; set; } = null!;
    public AssignmentFolder? ParentFolder { get; set; }
}

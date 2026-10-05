using TuteClass.Domain.Common;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Domain.Entities.Materials;

public sealed class MaterialFolder : SoftDeletableEntity
{
    public Guid FolderId { get; set; } = Guid.NewGuid();
    public Guid OwnerId { get; set; }
    public User Owner { get; set; } = null!;
    public Guid? ParentFolderId { get; set; }
    public MaterialFolder? Parent { get; set; }
    public string Name { get; set; } = string.Empty;
    public string NormalizedName { get; set; } = string.Empty;
}

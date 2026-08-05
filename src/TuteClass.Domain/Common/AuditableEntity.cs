namespace TuteClass.Domain.Common;

/// <summary>
/// Soft-deletable entity with full audit fields (Created/Updated by).
/// </summary>
public abstract class AuditableEntity : SoftDeletableEntity
{
    public Guid? CreatedByUserId { get; set; }

    public Guid? UpdatedByUserId { get; set; }
}

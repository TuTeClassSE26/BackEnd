namespace TuteClass.Domain.Common;

public abstract class AuditableEntity : BaseEntity
{
    public DateTime CreatedAtUtc { get; protected set; } = DateTime.UtcNow;

    public string? CreatedBy { get; protected set; }

    public DateTime? LastModifiedAtUtc { get; protected set; }

    public string? LastModifiedBy { get; protected set; }
}

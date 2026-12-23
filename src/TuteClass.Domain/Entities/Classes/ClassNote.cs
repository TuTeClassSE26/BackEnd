namespace TuteClass.Domain.Entities.Classes;

/// <summary>
/// Teacher-authored class note (rules / reminders). Hard-deleted — not soft-deletable.
/// </summary>
public class ClassNote
{
    public Guid ClassNoteId { get; set; } = Guid.NewGuid();

    public Guid ClassId { get; set; }

    public string Content { get; set; } = string.Empty;

    public Guid CreatedByUserId { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime? UpdatedAt { get; set; }

    public Guid? UpdatedByUserId { get; set; }

    public ClassEntity Class { get; set; } = null!;

    public User CreatedByUser { get; set; } = null!;
}

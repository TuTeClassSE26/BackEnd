namespace TuteClass.Domain.Entities.Classes;

/// <summary>
/// Per-user personal todo within a class. Hard-deleted — not soft-deletable.
/// </summary>
public class ClassTodo
{
    public Guid ClassTodoId { get; set; } = Guid.NewGuid();

    public Guid ClassId { get; set; }

    public Guid OwnerUserId { get; set; }

    public string Title { get; set; } = string.Empty;

    public bool IsCompleted { get; set; }

    public DateTime? DueAt { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime? UpdatedAt { get; set; }

    public ClassEntity Class { get; set; } = null!;

    public User OwnerUser { get; set; } = null!;
}

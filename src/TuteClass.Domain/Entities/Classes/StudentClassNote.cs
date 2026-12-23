using TuteClass.Domain.Common;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Domain.Entities.Classes;

/// <summary>Per-student note inside one class (popup Ghi chú). Not ClassNotes.</summary>
public class StudentClassNote : SoftDeletableEntity
{
    public Guid NoteId { get; set; } = Guid.NewGuid();

    public Guid ClassId { get; set; }

    public Guid StudentId { get; set; }

    public string Title { get; set; } = string.Empty;

    public string Content { get; set; } = string.Empty;

    public ClassEntity Class { get; set; } = null!;

    public StudentProfile Student { get; set; } = null!;
}

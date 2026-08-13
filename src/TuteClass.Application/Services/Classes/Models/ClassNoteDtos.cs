namespace TuteClass.Application.Services.Classes.Models;

public sealed record ClassNoteDto(
    Guid NoteId,
    Guid ClassId,
    string Content,
    Guid CreatedByUserId,
    DateTime CreatedAt,
    DateTime? UpdatedAt);

public sealed record CreateClassNoteInput(string Content);

public sealed record UpdateClassNoteInput(string Content);

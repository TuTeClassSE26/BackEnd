namespace TuteClass.Application.Services.Classes.Models;

public sealed record ClassTodoDto(
    Guid TodoId,
    Guid ClassId,
    Guid OwnerUserId,
    string Title,
    bool IsCompleted,
    DateTime? DueAt,
    DateTime CreatedAt,
    DateTime? UpdatedAt);

public sealed record CreateClassTodoInput(string Title, DateTime? DueAt);

public sealed record UpdateClassTodoInput(string Title, bool IsCompleted, DateTime? DueAt);

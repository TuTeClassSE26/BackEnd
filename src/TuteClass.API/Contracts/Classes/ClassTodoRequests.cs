namespace TuteClass.API.Contracts.Classes;

public sealed record CreateClassTodoRequest(string Title, DateTime? DueAt);

public sealed record UpdateClassTodoRequest(string Title, bool IsCompleted, DateTime? DueAt);

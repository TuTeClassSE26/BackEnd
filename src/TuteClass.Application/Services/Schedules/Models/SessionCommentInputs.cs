namespace TuteClass.Application.Services.Schedules.Models;

/// <summary>New session comment. A reply to a reply is attached to its root comment (one reply level).</summary>
public sealed record CreateSessionCommentInput(
    string? Content,
    Guid? ParentCommentId);

public sealed record UpdateSessionCommentInput(string? Content);

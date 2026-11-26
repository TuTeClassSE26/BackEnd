using TuteClass.Application.Services.Schedules.Models;

namespace TuteClass.API.Contracts.Schedules;

public sealed record UpdateSessionLessonRequest(
    string? Title,
    string? ContentSummary,
    string? TeacherNote)
{
    public UpdateSessionLessonInput ToInput()
        => new(Title, ContentSummary, TeacherNote);
}

public sealed record CreateSessionCommentRequest(
    string? Content,
    Guid? ParentCommentId)
{
    public CreateSessionCommentInput ToInput()
        => new(Content, ParentCommentId);
}

public sealed record UpdateSessionCommentRequest(string? Content)
{
    public UpdateSessionCommentInput ToInput()
        => new(Content);
}

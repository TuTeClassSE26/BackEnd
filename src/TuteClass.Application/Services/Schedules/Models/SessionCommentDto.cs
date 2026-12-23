namespace TuteClass.Application.Services.Schedules.Models;

public sealed record SessionCommentListDto(
    bool CanComment,
    string? CannotCommentReason,
    List<SessionCommentDto> Comments);

public sealed record SessionCommentAuthorDto(
    Guid UserId,
    string FullName,
    string? AvatarUrl,
    string Role);

/// <summary>A root comment carries its replies; a reply has an empty reply list.</summary>
public sealed record SessionCommentDto(
    Guid CommentId,
    Guid? ParentCommentId,
    string Content,
    SessionCommentAuthorDto Author,
    DateTime CreatedAt,
    DateTime? UpdatedAt,
    bool IsEdited,
    bool CanEdit,
    bool CanDelete,
    List<SessionCommentDto> Replies);

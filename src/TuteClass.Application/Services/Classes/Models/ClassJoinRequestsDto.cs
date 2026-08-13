namespace TuteClass.Application.Services.Classes.Models;

public sealed record ClassJoinRequestsInput(
    Guid ClassId,
    string? Q,
    int Page,
    int PageSize);

public sealed record ClassJoinRequestsDto(
    Guid ClassId,
    string ClassName,
    IReadOnlyList<ClassJoinRequestItemDto> Items,
    int Page,
    int PageSize,
    int TotalCount);

public sealed record ClassJoinRequestItemDto(
    Guid StudentId,
    string FullName,
    string Email,
    string? AvatarUrl,
    DateTime RequestedAt);

public sealed record ManageJoinRequestInput(Guid ClassId, Guid StudentId);

public sealed record ManageJoinRequestResultDto(
    Guid ClassId,
    Guid StudentId,
    Guid ClassStudentId,
    string EnrollmentStatus,
    DateTime JoinedAt,
    DateTime? UpdatedAt);

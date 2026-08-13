namespace TuteClass.Application.Services.Classes.Models;

public sealed record ClassInvitationsListDto(
    Guid ClassId,
    string ClassName,
    IReadOnlyList<ClassInvitationDto> Items);

public sealed record UpdateClassInvitationInput(
    int? MaxUses,
    DateTime? ExpiresAt,
    bool IsActive);

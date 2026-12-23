namespace TuteClass.Application.Services.Classes.Models;

public sealed record ClassInvitationDto(
    Guid InvitationId,
    Guid ClassId,
    string InviteCode,
    string InviteToken,
    string InviteLink,
    int? MaxUses,
    int UsedCount,
    DateTime? ExpiresAt,
    bool IsActive,
    Guid CreatedByUserId,
    DateTime CreatedAt);

namespace TuteClass.API.Contracts.Classes;

public sealed record UpdateClassInvitationRequest(
    int? MaxUses,
    DateTimeOffset? ExpiresAt,
    bool IsActive);

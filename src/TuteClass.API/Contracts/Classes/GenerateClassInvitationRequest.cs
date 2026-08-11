namespace TuteClass.API.Contracts.Classes;

public sealed record GenerateClassInvitationRequest(
    int? MaxUses,
    DateTime? ExpiresAt);

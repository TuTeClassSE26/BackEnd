namespace TuteClass.API.Contracts.Classes;

public sealed record GenerateClassInvitationRequest(
    int? MaxUses,
    DateTimeOffset? ExpiresAt);

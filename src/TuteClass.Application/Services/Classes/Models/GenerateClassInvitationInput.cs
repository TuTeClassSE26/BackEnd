namespace TuteClass.Application.Services.Classes.Models;

public sealed record GenerateClassInvitationInput(
    int? MaxUses,
    DateTime? ExpiresAt);

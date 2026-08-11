using TuteClass.Application.Services.Classes.Models;

namespace TuteClass.Application.Services.Classes;

/// <summary>
/// Skeleton for Classes use cases. Add methods here - do not create another service for this module.
/// </summary>
public interface IClassService
{
    Task<ClassInvitationDto> GenerateInvitationAsync(
        Guid classId,
        GenerateClassInvitationInput input,
        CancellationToken cancellationToken = default);
}

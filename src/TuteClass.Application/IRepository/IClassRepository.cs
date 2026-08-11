namespace TuteClass.Application.IRepository;

/// <summary>
/// Persistence port for Classes. Add query/command methods here - do not create a duplicate repository interface.
/// </summary>
public interface IClassRepository
{
    Task<ClassEntity?> GetByIdAsync(Guid classId, CancellationToken cancellationToken = default);

    Task<bool> InviteCodeExistsAsync(string inviteCode, CancellationToken cancellationToken = default);

    Task<bool> InviteTokenExistsAsync(string inviteToken, CancellationToken cancellationToken = default);

    Task AddInvitationAsync(ClassInvitation invitation, CancellationToken cancellationToken = default);
}

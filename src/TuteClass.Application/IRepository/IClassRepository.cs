using TuteClass.Domain.Entities.Classes;

namespace TuteClass.Application.IRepository;

/// <summary>
/// Persistence port for Classes. Add query/command methods here - do not create a duplicate repository interface.
/// </summary>
public interface IClassRepository
{
    Task<bool> ExistsByTeacherAndNormalizedNameAsync(
        Guid teacherId,
        string normalizedClassName,
        CancellationToken cancellationToken = default);

    Task AddAsync(ClassEntity classEntity, CancellationToken cancellationToken = default);

    Task<ClassEntity?> GetByIdWithDetailsAsync(Guid classId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Active memberships for a student, ordered by JoinedAt ascending.
    /// Includes Class → Subject, Class → Teacher → User.
    /// </summary>
    Task<IReadOnlyList<ClassStudent>> GetActiveEnrollmentsForStudentAsync(
        Guid studentId,
        CancellationToken cancellationToken = default);
    Task<ClassEntity?> GetByIdAsync(Guid classId, CancellationToken cancellationToken = default);

    Task<bool> InviteCodeExistsAsync(string inviteCode, CancellationToken cancellationToken = default);

    Task<bool> InviteTokenExistsAsync(string inviteToken, CancellationToken cancellationToken = default);

    Task AddInvitationAsync(ClassInvitation invitation, CancellationToken cancellationToken = default);
}

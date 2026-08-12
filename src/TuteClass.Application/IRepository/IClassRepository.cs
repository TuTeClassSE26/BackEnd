using TuteClass.Domain.Entities.Classes;

namespace TuteClass.Application.IRepository;

/// <summary>
/// Persistence port for Classes. Add query/command methods here — do not create a duplicate repository interface.
/// </summary>
public interface IClassRepository
{
    /// <summary>
    /// Active memberships for a student, ordered by JoinedAt ascending.
    /// Includes Class → Subject, Class → Teacher → User.
    /// </summary>
    Task<IReadOnlyList<ClassStudent>> GetActiveEnrollmentsForStudentAsync(
        Guid studentId,
        CancellationToken cancellationToken = default);
}

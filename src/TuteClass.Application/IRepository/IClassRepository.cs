using TuteClass.Domain.Entities.Classes;

namespace TuteClass.Application.IRepository;

/// <summary>
/// Persistence port for Classes. Add query/command methods here — do not create a duplicate repository interface.
/// </summary>
public interface IClassRepository
{
    Task<bool> ExistsByTeacherAndNormalizedNameAsync(
        Guid teacherId,
        string normalizedClassName,
        CancellationToken cancellationToken = default);

    Task AddAsync(ClassEntity classEntity, CancellationToken cancellationToken = default);

    Task<ClassEntity?> GetByIdWithDetailsAsync(Guid classId, CancellationToken cancellationToken = default);
}

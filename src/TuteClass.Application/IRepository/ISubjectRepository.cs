using TuteClass.Domain.Entities.Subjects;

namespace TuteClass.Application.IRepository;

/// <summary>
/// Persistence port for Subjects. Add query/command methods here — do not create a duplicate repository interface.
/// </summary>
public interface ISubjectRepository
{
    Task<IReadOnlyList<Subject>> GetAllActiveAsync(
        CancellationToken cancellationToken = default);

    Task<Subject?> GetByIdAsync(Guid subjectId, CancellationToken cancellationToken = default);
}

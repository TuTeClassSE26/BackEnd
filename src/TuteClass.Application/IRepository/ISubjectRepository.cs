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

    Task<Subject?> GetByNormalizedNameAsync(string normalizedName, CancellationToken cancellationToken = default);

    Task<(IReadOnlyList<Subject> Subjects, int TotalCount)> GetPagedSubjectsAsync(
        int page,
        int pageSize,
        string? search,
        string? status,
        CancellationToken cancellationToken = default);

    Task<int> CountClassesAsync(Guid subjectId, CancellationToken cancellationToken = default);

    void Add(Subject subject);

    Task<(IReadOnlyList<SubjectRequest> Requests, int TotalCount)> GetSubjectRequestsAsync(
        int page,
        int pageSize,
        string? status,
        CancellationToken cancellationToken = default);

    Task<SubjectRequest?> GetSubjectRequestByIdAsync(Guid requestId, CancellationToken cancellationToken = default);

    Task<int> CountSubjectRequestsAsync(string status, CancellationToken cancellationToken = default);

    Task<bool> HasPendingSubjectRequestAsync(
        Guid teacherId,
        string normalizedName,
        CancellationToken cancellationToken = default);

    void AddSubjectRequest(SubjectRequest request);
}

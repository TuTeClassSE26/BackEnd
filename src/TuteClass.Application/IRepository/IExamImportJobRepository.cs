using TuteClass.Domain.Entities.ExamImports;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.IRepository;

public interface IExamImportJobRepository
{
    Task AddAsync(ExamImportJob job, CancellationToken cancellationToken = default);

    Task<ExamImportJob?> GetByIdAsync(
        Guid jobId,
        bool asNoTracking = false,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ExamImportJob>> GetByTeacherIdAsync(
        Guid teacherId,
        ExamImportStatus? status = null,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default);

    Task UpdateAsync(ExamImportJob job, CancellationToken cancellationToken = default);
}

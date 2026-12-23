using TuteClass.Application.Services.Admin.Models;
using TuteClass.Application.Services.Subjects.Models;

namespace TuteClass.Application.Services.Subjects;

public interface ISubjectService
{
    Task<IReadOnlyList<SubjectDto>> GetAllActiveAsync(CancellationToken cancellationToken = default);

    Task<AdminPagedResult<SubjectDto>> GetPagedSubjectsAsync(
        int page,
        int pageSize,
        string? search,
        string? status,
        CancellationToken cancellationToken = default);

    Task<SubjectDto> CreateSubjectAsync(CreateSubjectInput input, CancellationToken cancellationToken = default);

    Task<SubjectDto?> UpdateSubjectAsync(Guid subjectId, UpdateSubjectInput input, CancellationToken cancellationToken = default);

    Task<bool> DeleteSubjectAsync(Guid subjectId, CancellationToken cancellationToken = default);

    Task<AdminPagedResult<SubjectRequestDto>> GetSubjectRequestsAsync(
        int page,
        int pageSize,
        string? status,
        CancellationToken cancellationToken = default);

    Task<SubjectRequestDto> CreateSubjectRequestAsync(CreateSubjectRequestInput input, CancellationToken cancellationToken = default);

    Task<bool> ApproveSubjectRequestAsync(Guid requestId, CancellationToken cancellationToken = default);

    Task<bool> RejectSubjectRequestAsync(Guid requestId, string? reviewNote, CancellationToken cancellationToken = default);
}

using TuteClass.Application.Services.ExamImports.Models;

namespace TuteClass.Application.Services.ExamImports;

public interface IExamImportService
{
    Task<ExamImportUploadResultDto> UploadExamImportAsync(
        UploadExamImportInput input,
        CancellationToken cancellationToken = default);

    Task<ExamImportJobStatusDto> GetJobStatusAsync(
        Guid jobId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ExamImportDraftListItemDto>> GetDraftsByClassAsync(
        Guid classId,
        CancellationToken cancellationToken = default);
}

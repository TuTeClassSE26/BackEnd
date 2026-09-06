using TuteClass.Application.Services.ExamImports.Models;

namespace TuteClass.Application.Services.ExamImports;

public interface IExamImportReviewService
{
    Task<ExamImportReviewDto> GetReviewAsync(Guid jobId, CancellationToken cancellationToken = default);

    Task<ExamImportReviewQuestionDto> UpdateQuestionAsync(
        Guid jobId,
        Guid questionId,
        UpdateExamImportQuestionInput input,
        CancellationToken cancellationToken = default);

    Task<ExamImportQuestionScoresDto> UpdateQuestionScoresAsync(
        Guid jobId,
        UpdateExamImportQuestionScoresInput input,
        CancellationToken cancellationToken = default);

    Task<ExamImportJobStatusDto> VerifyImportAsync(Guid jobId, CancellationToken cancellationToken = default);

    Task<ExamImportJobStatusDto> ReopenReviewAsync(Guid jobId, CancellationToken cancellationToken = default);
}

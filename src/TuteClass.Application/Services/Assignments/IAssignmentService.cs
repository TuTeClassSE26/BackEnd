using TuteClass.Application.Services.Assignments.Models;

namespace TuteClass.Application.Services.Assignments;

/// <summary>
/// Assignments use cases. Add methods here — do not create another service for this module.
/// </summary>
public interface IAssignmentService
{
    Task<AntiCheatPage<TeacherAntiCheatAttemptDto>> GetAntiCheatReportAsync(Guid assignmentId, int page = 1, int pageSize = 20, CancellationToken cancellationToken = default);
    Task<AntiCheatPage<TeacherViolationDto>> GetAttemptViolationsAsync(Guid assignmentId, Guid attemptId, int page = 1, int pageSize = 20, CancellationToken cancellationToken = default);
    Task<ViolationResultDto> ReportViolationAsync(Guid attemptId, ReportViolationInput input,
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<TeacherAssignmentListItemDto>> GetTeacherAssignmentsByClassAsync(
        Guid classId,
        CancellationToken cancellationToken = default);

    Task<PublishedExamResultDto> PublishExamAsync(
        Guid jobId,
        PublishExamInput input,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<StudentExamSummaryDto>> GetPublishedExamsAsync(
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<StudentExamSummaryDto>> GetPublishedExamsAsync(
        Guid classId,
        CancellationToken cancellationToken = default);

    Task<StudentExamDetailDto> GetExamDetailAsync(Guid examId, CancellationToken cancellationToken = default);

    Task<StudentAttemptStartDto> StartAttemptAsync(Guid examId, CancellationToken cancellationToken = default);

    Task<StudentAttemptDto> GetAttemptQuestionsAsync(Guid attemptId, CancellationToken cancellationToken = default);

    Task SaveAnswerAsync(
        Guid attemptId,
        Guid questionId,
        SaveStudentAnswerInput input,
        CancellationToken cancellationToken = default);

    Task<StudentAttemptResultDto> SubmitAttemptAsync(Guid attemptId, CancellationToken cancellationToken = default);

    Task<StudentAttemptResultDto> GetAttemptResultAsync(Guid attemptId, CancellationToken cancellationToken = default);

    Task<ExamImportUploadResultDto> UploadExamImportAsync(
        UploadExamImportInput input,
        CancellationToken cancellationToken = default);

    Task<ExamImportJobStatusDto> GetJobStatusAsync(
        Guid jobId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ExamImportDraftListItemDto>> GetDraftsByClassAsync(
        Guid classId,
        CancellationToken cancellationToken = default);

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

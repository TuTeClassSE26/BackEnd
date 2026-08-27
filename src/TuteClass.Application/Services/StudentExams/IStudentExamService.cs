using TuteClass.Application.Services.StudentExams.Models;

namespace TuteClass.Application.Services.StudentExams;

public interface IStudentExamService
{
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
}

using TuteClass.Application.Services.EssayGrading.Models;

namespace TuteClass.Application.Services.EssayGrading;

public interface IEssayGradingService
{
    Task<RubricDto> GenerateRubricAsync(GenerateRubricInput input, CancellationToken cancellationToken = default);

    Task<RubricDto> SaveRubricAsync(SaveRubricInput input, CancellationToken cancellationToken = default);

    Task<RubricDto?> GetRubricAsync(Guid assignmentId, Guid? questionId = null, CancellationToken cancellationToken = default);

    Task<ConfirmRubricResultDto> ConfirmAndRegradeAsync(ConfirmRubricInput input, CancellationToken cancellationToken = default);

    Task<OcrProcessResultDto> ProcessOcrAsync(OcrProcessInput input, CancellationToken cancellationToken = default);

    Task<StudentSubmissionResultDto> SubmitStudentAnswerAsync(StudentSubmissionInput input, CancellationToken cancellationToken = default);

    Task<SingleQuestionEvaluationResultDto> EvaluateSingleQuestionAsync(EvaluateSingleQuestionInput input, CancellationToken cancellationToken = default);

    Task<SubmissionEvaluationResultDto> GradeSubmissionAsync(GradeSubmissionInput input, CancellationToken cancellationToken = default);

    Task<BatchGradeJobStatusDto> StartBatchGradeJobAsync(StartBatchGradeJobInput input, CancellationToken cancellationToken = default);

    Task<BatchGradeJobStatusDto> CreateJobStatusAsync(Guid assignmentId, int totalSubmissionsQueued, CancellationToken cancellationToken = default);

    Task<BatchGradeJobStatusDto?> GetBatchJobStatusAsync(Guid jobId, CancellationToken cancellationToken = default);

    Task<PublishGradesResultDto> PublishGradesAsync(PublishGradesInput input, CancellationToken cancellationToken = default);

    Task<BatchRubricGenerateResultDto> GenerateRubricsBatchAsync(BatchRubricGenerateInput input, CancellationToken cancellationToken = default);
}

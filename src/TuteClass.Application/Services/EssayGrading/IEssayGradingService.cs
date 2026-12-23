using TuteClass.Application.Services.EssayGrading.Models;

namespace TuteClass.Application.Services.EssayGrading;

public interface IEssayGradingService
{
    Task<TeacherReferencePreview> GetTeacherReferencePreviewAsync(Guid attachmentId, CancellationToken ct = default);
    Task<TeacherReferenceState> GetTeacherReferenceAsync(Guid assignmentId, Guid questionId, CancellationToken ct = default);
    Task<TeacherReferenceState> UpdateTeacherReferenceAsync(Guid assignmentId, Guid questionId, UpdateTeacherReferenceInput input, CancellationToken ct = default);
    Task<TeacherReferenceState> UploadTeacherReferenceAsync(Guid assignmentId, Guid questionId, int expectedVersion, Stream content, string fileName, long length, CancellationToken ct = default);
    Task<TeacherReferenceState> ExtractTeacherReferenceAsync(Guid assignmentId, Guid questionId, ReferenceVersionInput input, CancellationToken ct = default);
    Task<TeacherReferenceState> ApproveTeacherReferenceAsync(Guid assignmentId, Guid questionId, ApproveTeacherReferenceInput input, CancellationToken ct = default);
    Task<RubricDto> GenerateRubricAsync(GenerateRubricInput input, CancellationToken cancellationToken = default);

    Task<RubricDto> SaveRubricAsync(SaveRubricInput input, CancellationToken cancellationToken = default);

    Task<RubricDto?> GetRubricAsync(Guid assignmentId, Guid? questionId = null, CancellationToken cancellationToken = default);

    Task<ConfirmRubricResultDto> ConfirmAndRegradeAsync(ConfirmRubricInput input, CancellationToken cancellationToken = default);

    Task<OcrProcessResultDto> ProcessOcrAsync(OcrProcessInput input, CancellationToken cancellationToken = default);

    Task<StudentSubmissionResultDto> SubmitStudentAnswerAsync(StudentSubmissionInput input, CancellationToken cancellationToken = default);

    Task<SingleQuestionEvaluationResultDto> EvaluateSingleQuestionAsync(EvaluateSingleQuestionInput input, CancellationToken cancellationToken = default);

    Task<SubmissionEvaluationResultDto> GradeSubmissionAsync(GradeSubmissionInput input, CancellationToken cancellationToken = default);

    Task<BatchGradeJobStatusDto> StartBatchGradeJobAsync(StartBatchGradeJobInput input, CancellationToken cancellationToken = default);

    Task<RubricDto?> GetRubricByIdAsync(Guid rubricId, CancellationToken cancellationToken = default);

    Task<BatchGradeJobStatusDto?> GetBatchJobStatusAsync(Guid jobId, CancellationToken cancellationToken = default);

    Task<PublishGradesResultDto> PublishGradesAsync(PublishGradesInput input, CancellationToken cancellationToken = default);

    Task<BatchRubricGenerateResultDto> GenerateRubricsBatchAsync(BatchRubricGenerateInput input, CancellationToken cancellationToken = default);
}

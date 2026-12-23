using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Application.Services.Assignments.Models.AiContracts;

namespace TuteClass.Application.Services.Assignments;

/// <summary>
/// Assignments use cases. Add methods here — do not create another service for this module.
/// </summary>
public interface IAssignmentService
{
    /// <summary>
    /// Background job: due-soon reminders, deadline-passed summary for teachers, and grading-completed notices.
    /// </summary>
    Task ProcessDeadlineNotificationsAsync(CancellationToken cancellationToken = default);
    Task TryNotifyGradingCompletedAsync(Guid assignmentId, CancellationToken cancellationToken = default);
    Task<TuteClass.Application.Services.EssayGrading.Models.OcrProcessResultDto> OcrEssayAnswerAttachmentAsync(
        Guid attemptId, Guid questionId, Guid attachmentId, CancellationToken cancellationToken = default);
    Task<AssignmentBankPage> GetAssignmentBankAsync(Guid? folderId, string? search, int page = 1, int pageSize = 20, Guid? forClassId = null, CancellationToken cancellationToken = default);
    Task<AssignmentFolderListing> GetAssignmentFoldersAsync(Guid? parentFolderId, CancellationToken cancellationToken = default);
    Task<AssignmentFolderDto> CreateAssignmentFolderAsync(string name, Guid? parentFolderId, CancellationToken cancellationToken = default);
    Task<AssignmentFolderDto> RenameAssignmentFolderAsync(Guid folderId, string name, Guid expectedVersion, CancellationToken cancellationToken = default);
    Task<AssignmentFolderDto> MoveAssignmentFolderAsync(Guid folderId, Guid? parentFolderId, Guid expectedVersion, CancellationToken cancellationToken = default);
    Task<BankAssignmentDto> MoveBankAssignmentAsync(Guid assignmentId, Guid? folderId, Guid expectedVersion, CancellationToken cancellationToken = default);
    Task<BankAssignmentDetailDto> GetBankAssignmentDetailAsync(Guid assignmentId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<BankReuseTargetDto>> GetBankReuseTargetsAsync(Guid assignmentId, CancellationToken cancellationToken = default);
    Task<BankDraftDto> CreateBankDraftAsync(Guid assignmentId, CreateBankDraftInput input, CancellationToken cancellationToken = default);
    Task<ReusedAssignmentDto> ReuseBankAssignmentAsync(Guid assignmentId, ReuseBankAssignmentInput input, CancellationToken cancellationToken = default);
    Task<BankAssignmentDto> RemoveBankAssignmentAsync(Guid assignmentId, Guid expectedVersion, CancellationToken cancellationToken = default);
    Task<DeleteAssignmentFolderResult> DeleteAssignmentFolderAsync(Guid folderId, string mode, Guid expectedVersion, CancellationToken cancellationToken = default);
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

    Task<StudentDashboardDto> GetStudentDashboardAsync(
        Guid? classId,
        string? range,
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

    Task<StartAssignmentAiGenerateResultDto> StartAssignmentAiGenerateAsync(
        StartAssignmentAiGenerateInput input,
        CancellationToken cancellationToken = default);

    Task<ExamImportJobStatusDto> GetJobStatusAsync(
        Guid jobId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ExamImportDraftListItemDto>> GetDraftsByClassAsync(
        Guid classId,
        CancellationToken cancellationToken = default);

    Task<ExamImportSaveDraftResultDto> SaveExamImportDraftAsync(
        Guid jobId,
        CancellationToken cancellationToken = default);

    Task<ExamImportReviewDto> GetReviewAsync(Guid jobId, CancellationToken cancellationToken = default);

    Task<ExamImportFigureUploadResultDto> UploadExamImportFigureAsync(
        Guid jobId,
        ExamImportFigureUploadInput input,
        CancellationToken cancellationToken = default);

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

    Task<ExamImportQuestionAiEditAcceptedDto> RequestQuestionAiEditAsync(
        Guid jobId,
        Guid questionId,
        RequestExamImportQuestionAiEditInput input,
        CancellationToken cancellationToken = default);

    Task<ExamImportQuestionAiEditDto> GetQuestionAiEditAsync(
        Guid jobId,
        Guid editId,
        CancellationToken cancellationToken = default);

    Task<TeacherAssignmentGradingDto> GetTeacherGradingAsync(
        Guid assignmentId,
        CancellationToken cancellationToken = default);

    Task<TeacherAttemptGradeResultDto> SaveTeacherAttemptGradesAsync(
        Guid assignmentId,
        Guid attemptId,
        SaveTeacherAttemptGradesInput input,
        CancellationToken cancellationToken = default);

    Task<UnpublishExamResultDto> UnpublishExamAsync(
        Guid assignmentId,
        CancellationToken cancellationToken = default);

    Task<StudentAnswerAttachmentDto> UploadEssayAnswerFileAsync(
        Guid attemptId,
        Guid questionId,
        ExamImportFigureUploadInput input,
        CancellationToken cancellationToken = default);

    Task DeleteEssayAnswerFileAsync(
        Guid attemptId,
        Guid questionId,
        Guid attachmentId,
        CancellationToken cancellationToken = default);

    // Teacher On-demand Assisted Grading (Action 1, 2, 3)
    Task<SingleQuestionAiEvaluationResultDto> EvaluateSingleQuestionWithAiAsync(
        Guid attemptId,
        Guid questionId,
        CancellationToken cancellationToken = default);

    Task<SubmissionAiEvaluationResultDto> EvaluateSubmissionQuestionsWithAiAsync(
        Guid attemptId,
        CancellationToken cancellationToken = default);

    Task<BatchClassAiGradingResultDto> BatchGradeClassWithAiAsync(
        Guid assignmentId,
        CancellationToken cancellationToken = default);

    /// <param name="supersedeInFlight">
    /// True for a regrade after a rubric change: replaces AI jobs still running. False (a plain "grade the class")
    /// refuses while earlier jobs for the same submissions are still running, so a double click is not billed twice.
    /// </param>
    Task<BatchClassAiGradingResultDto> BatchGradeClassWithAiAsync(
        Guid assignmentId,
        bool supersedeInFlight,
        CancellationToken cancellationToken = default);

    Task<StudentSavedAnswerDto> ConfirmGradeAnswerAsync(
        Guid attemptId,
        Guid questionId,
        ConfirmGradeAnswerInput input,
        CancellationToken cancellationToken = default);

    Task<StudentAttemptResultDto> FinalizeAttemptGradingAsync(
        Guid attemptId,
        CancellationToken cancellationToken = default);

    Task HandleProgressEventAsync(ExamImportProgressEvent evt, CancellationToken cancellationToken = default);

    Task HandleCompletedEventAsync(ExamImportCompletedEvent evt, CancellationToken cancellationToken = default);

    Task HandleFailedEventAsync(ExamImportFailedEvent evt, CancellationToken cancellationToken = default);

    Task HandleAssignmentGenerateProgressEventAsync(
        AssignmentGenerateProgressEvent evt,
        CancellationToken cancellationToken = default);

    Task HandleAssignmentGenerateCompletedEventAsync(
        AssignmentGenerateCompletedEvent evt,
        CancellationToken cancellationToken = default);

    Task HandleAssignmentGenerateFailedEventAsync(
        AssignmentGenerateFailedEvent evt,
        CancellationToken cancellationToken = default);

    Task HandleQuestionEditCompletedEventAsync(
        QuestionEditCompletedEvent evt,
        CancellationToken cancellationToken = default);

    Task HandleQuestionEditFailedEventAsync(
        QuestionEditFailedEvent evt,
        CancellationToken cancellationToken = default);

    Task<AttemptAnnotationSnapshotDto> GetAttemptAnnotationsAsync(
        Guid assignmentId,
        Guid attemptId,
        Guid questionId,
        Guid attachmentId,
        CancellationToken cancellationToken = default);

    Task<AttemptAnnotationSnapshotDto> SaveAttemptAnnotationsAsync(
        Guid assignmentId,
        Guid attemptId,
        Guid questionId,
        Guid attachmentId,
        SaveAttemptAnnotationsInput input,
        CancellationToken cancellationToken = default);

    Task<DocxStructuredPreviewDto> GetAttemptDocxPreviewAsync(
        Guid assignmentId,
        Guid attemptId,
        Guid questionId,
        Guid attachmentId,
        CancellationToken cancellationToken = default);

    Task<TeacherAttachmentFileDto> GetAttemptAttachmentFileAsync(
        Guid assignmentId,
        Guid attemptId,
        Guid questionId,
        Guid attachmentId,
        CancellationToken cancellationToken = default);

    Task<TeacherAttachmentFileDto> GetStudentAttemptAttachmentFileAsync(
        Guid attemptId,
        Guid questionId,
        Guid attachmentId,
        CancellationToken cancellationToken = default);

    Task<DocxStructuredPreviewDto> GetStudentAttemptDocxPreviewAsync(
        Guid attemptId,
        Guid questionId,
        Guid attachmentId,
        CancellationToken cancellationToken = default);
}

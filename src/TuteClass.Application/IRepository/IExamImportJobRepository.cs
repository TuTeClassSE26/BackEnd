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

    Task<ExamImportJob?> GetByAssignmentIdAsync(
        Guid assignmentId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ExamImportJob>> GetByTeacherIdAsync(
        Guid teacherId,
        ExamImportStatus? status = null,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Draft exam-import jobs for a class (ReviewRequired / Verified only), newest first.
    /// Includes Session (+ Lesson) when the linked schedule row is still available.
    /// </summary>
    Task<IReadOnlyList<ExamImportJob>> GetDraftsByClassIdAsync(
        Guid classId,
        Guid teacherId,
        CancellationToken cancellationToken = default);

    void Update(ExamImportJob job);

    Task<IReadOnlyList<ExamImportQuestionCorrection>> GetCorrectionsByJobIdAsync(
        Guid jobId,
        CancellationToken cancellationToken = default);

    Task<ExamImportQuestionCorrection?> GetCorrectionAsync(
        Guid jobId,
        Guid questionId,
        CancellationToken cancellationToken = default);

    Task AddCorrectionAsync(
        ExamImportQuestionCorrection correction,
        CancellationToken cancellationToken = default);

    void UpdateCorrection(ExamImportQuestionCorrection correction);

    Task AddQuestionAiEditAsync(
        ExamImportQuestionAiEdit edit,
        CancellationToken cancellationToken = default);

    Task<ExamImportQuestionAiEdit?> GetQuestionAiEditAsync(
        Guid jobId,
        Guid editId,
        CancellationToken cancellationToken = default);

    void UpdateQuestionAiEdit(ExamImportQuestionAiEdit edit);
}
